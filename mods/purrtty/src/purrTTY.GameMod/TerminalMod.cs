using Brutal.ImGuiApi;
using purrTTY.Display.Configuration;
using purrTTY.Display.Diagnostics;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Rendering;
using purrTTY.Display.Theming;
using StarMap.API;
using purrTTY.Logging;
using purrTTY.GameMod.InWorld;
using purrTTY.GameMod.Layouts;
using purrTTY.GameMod.Layouts.UI;
using purrTTY.GameMod.UI;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace purrTTY.GameMod;

/// <summary>
///     KSA game mod for purrTTY terminal emulator.
///     Provides multi-window, multi-tab terminal sessions toggled with a
///     configurable hotkey and driven from Mods > purrTTY in StarMap's Mods menu
///     (menu content lives in <see cref="TerminalMenus"/>, installed by <c>Patcher</c>; this class owns
///     lifecycle, the toggle hotkey, and the settings modals).
/// </summary>
[StarMapMod]
public class TerminalMod
{

    private GhosttyTerminalController? _controller;
    private InWorldTerminalManager? _inWorld;

    // Set when PostRenderPatch ran this frame's upkeep, so OnAfterFrame does not run it again.
    private bool _frameTicked;

    /// <summary>The loaded mod (null before <see cref="OnFullyLoaded"/> and after <see cref="Unload"/>), for patches.</summary>
    internal static TerminalMod? Current { get; private set; }
    private bool _isDisposed;
    private bool _isInitialized;
    private bool _terminalVisible;
    private ToggleHotkeyBinding _toggleHotkey = ToggleHotkeyBinding.Default;

    // Rendered shortcut text for the menu, rebuilt only when the binding
    // changes (the menu reads it every frame; ToShortcutString allocates).
    private string _toggleHotkeyShortcut = ToggleHotkeyBinding.Default.ToShortcutString();
    private ToggleHotkeyBinding _draftToggleHotkey = ToggleHotkeyBinding.Default;
    private ToggleHotkeyBinding? _lastCapturedToggleHotkey;
    private bool _isCapturingToggleHotkey;
    private bool _toggleHotkeyModalOpenRequested;
    private bool _toggleHotkeyModalOpen;
    private bool _hotkeyCloseRequested;
    private float _hotkeyBodyHeight;
    private readonly Dictionary<string, float2> _hotkeyPoints = new(StringComparer.Ordinal);
    private bool _suppressNextTerminalKeyboardInputFrame;

    private ThemeDialog? _themeDialog;

    private LayoutManager? _layoutManager;
    private LayoutManagerUI? _layoutUi;

    private bool IsTerminalVisible => _controller?.IsVisible ?? _terminalVisible;

    /// <summary>
    ///     Gets a value indicating whether the mod should be unloaded immediately.
    /// </summary>
    public bool ImmediateUnload => false;

    /// <summary>
    ///     Called after every game frame, also while the game UI is hidden (F2), when
    ///     <see cref="OnAfterUi"/> is not called. The frame's upkeep (<see cref="TickFrame"/>) normally ran
    ///     already, at the end of <c>Program.PostRender</c> (<see cref="Patches.PostRenderPatch"/>, inside the game
    ///     profiler's frame); this runs it only when that did not happen this frame.
    /// </summary>
    [StarMapAfterOnFrame]
    public void OnAfterFrame(double currentPlayerTime, double dtPlayer)
    {
        if (_frameTicked)
        {
            _frameTicked = false;
            return;
        }

        TickFrame(dtPlayer, fromPostRender: false);
    }

    /// <summary>
    ///     The frame's upkeep, once per game frame, the game UI shown or hidden: in-world terminals tick
    ///     their shells and rebuild their grids so they stay live on screen, and the text caches are trimmed.
    ///     The game profiler's <c>purrTTY.InWorld.Frame</c> row.
    /// </summary>
    internal void TickFrame(double dtPlayer, bool fromPostRender)
    {
        if (!_isInitialized || _isDisposed)
        {
            return;
        }

        _frameTicked = fromPostRender;
        using var zone = GameProfiler.Cpu(CpuRow.InWorldFrame);
        try
        {
            AgentKittyCommands.Tick(); // harness-only image churn; nothing without a running job
            _inWorld?.OnFrame(dtPlayer);
            TerminalText.TrimUnused();
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod frame upkeep error: {ex.Message}");
        }
    }

    /// <summary>
    ///     Called after the GUI is rendered.
    /// </summary>
    /// <param name="dt">Delta time.</param>
    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        if (!_isInitialized || _isDisposed)
        {
            return;
        }

        // The 2D windows (shell output, row rebuilds, ImGui calls) and the dialogs: purrTTY.Windows.
        using var zone = GameProfiler.Cpu(CpuRow.Windows);
        try
        {
            bool modalVisible = RenderToggleHotkeyModal();

            // The theme + in-world manager are non-modal windows now (drawn here / in
            // the in-world coordinator); they do not block the toggle hotkey.
            _themeDialog?.Render();

            // Layouts dialog: applying a layout creates in-world instances, which need an
            // active ImGui frame — so it is pumped here in OnAfterUi like the other dialogs.
            _layoutUi?.Draw();

            // Handle terminal toggle keybind (dynamic, defaults to F12). Suppressed
            // while the in-world terminal is focused so the key reaches that shell.
            if (!modalVisible && !InWorldTerminalManager.IsInputFocused && IsToggleHotkeyPressed())
            {
                bool wasVisible = IsTerminalVisible;
                ToggleTerminal();

                if (!wasVisible && IsTerminalVisible)
                {
                    // Swallow the hotkey press so printable toggle keys do not appear as terminal input when opening.
                    _suppressNextTerminalKeyboardInputFrame = true;
                }
            }

            // Update runs even while hidden: it drains hidden sessions' PTY
            // backlogs on a low cadence (their inboxes otherwise grow unbounded
            // under chatty output). Render() is also called unconditionally and
            // early-outs when hidden — that early-out clears the game-key gate
            // (_anyTerminalActive). Calling it only while visible would strand
            // the flag `true` after hiding a focused terminal, killing the
            // game's entire keyboard pipeline until the terminal is shown again.
            if (_controller != null)
            {
                _controller.Update((float)dt);
                _controller.Render();
            }

            // In-world terminals: manager UI. Their focus and input run every frame in
            // InWorldInputPatch (also with the game UI hidden); their shells tick in OnAfterFrame.
            _inWorld?.OnAfterGui(dt);
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod OnAfterUi error: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            // Don't let exceptions crash the game
        }
        finally
        {
            // After every terminal had its chance at the keyboard: if none took it
            // this frame (focus left, window hidden), report the keys still held,
            // or a kitty keyboard app (terminal-doom) keeps them held.
            TerminalInputEncoder.EndFrame();
        }
    }

    /// <summary>
    ///     Called when all mods are loaded.
    /// </summary>
    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        ModLog.Log.Debug("purrTTY OnFullyLoaded");
        try
        {
            // purrTTY's rows in the game's profiler (View > Profiler); without them the mod runs as before.
            GameProfiler.Register();
            if (GameProfiler.Error is { } refused)
            {
                ModLog.Log.Info($"purrTTY: the game's profiler will not show purrTTY's rows: {refused}");
            }

            Current = this;

            // patch() applies each Harmony patch independently and never throws —
            // an optional patch (menu fallback, console capture) failing must not
            // block terminal init, and a required one failing is logged loudly but
            // still lets the terminal come up.
            Patcher.patch();

            InitializeTerminal();

            // In-world render-to-texture quad (plans/GAME_SPACE_QUAD_PLAN.md).
            // Built here because the renderer is only live from OnFullyLoaded on.
            TryInitializeInWorld();

            // Layout manager (save/load/edit/tear-down sets of terminals) sits above both
            // the 2D controller and the in-world manager, so it is built last.
            TryInitializeLayouts();
        }
        catch (Exception ex)
        {
            ModLog.Log.Error($"purrTTY GameMod initialization failed: {ex.Message}");
        }
    }

    private void TryInitializeInWorld()
    {
        // The in-world terminal is menu-driven (Enable/Disable); the manager
        // auto-enables when persisted on, or when the PURRTTY_INWORLD dev gate is
        // set. Needs the controller's shared config + catalog (loading a second
        // config is the gotcha-6 config-revert trap).
        if (_controller == null)
        {
            return;
        }

        try
        {
            _inWorld = new InWorldTerminalManager();
            _inWorld.Initialize(_controller.Configuration, _controller.Catalog);

            TerminalMenus.OpenInWorldManager = () => _inWorld?.OpenManager();
            TerminalMenus.OpenScreenTerminalCreator = () => _inWorld?.OpenScreenTerminalCreator();
        }
        catch (Exception ex)
        {
            // Never let an experimental subsystem take the terminal down.
            ModLog.Log.Error($"purrTTY GameMod: in-world terminal init failed: {ex.Message}");
            _inWorld?.Dispose();
            _inWorld = null;
        }
    }

    private void TryInitializeLayouts()
    {
        if (_controller == null)
        {
            return;
        }

        try
        {
            // _inWorld may be null (in-world unavailable) — window-only layouts still work.
            _layoutManager = new LayoutManager(_controller, _inWorld, _controller.Catalog);
            _layoutUi = new LayoutManagerUI(_layoutManager);
            TerminalMenus.OpenLayoutManager = () => _layoutUi?.RequestOpen();
        }
        catch (Exception ex)
        {
            ModLog.Log.Error($"purrTTY GameMod: layout manager init failed: {ex.Message}");
            _layoutUi = null;
            _layoutManager = null;
        }
    }

    /// <summary>
    ///     Called for immediate loading.
    /// </summary>
    [StarMapImmediateLoad]
    public void OnImmediateLoad()
    {
        ModLog.Log.Debug("purrTTY OnImmediateLoad");
        // No immediate load logic needed
    }

    /// <summary>
    ///     Called when the mod is unloaded.
    /// </summary>
    [StarMapUnload]
    public void Unload()
    {
        ModLog.Log.Debug("purrTTY Unload");
        try
        {
            Patcher.unload();
            Current = null;
            GameProfiler.Unregister();

            DisposeResources();
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod unload error: {ex.Message}");
        }
    }

    /// <summary>
    /// Sets the production configuration directory path for persistent storage.
    /// This ensures theme configuration is saved to the user's Documents folder.
    /// Must be called BEFORE any ThemeConfiguration access.
    /// </summary>
    private void SetProductionConfigPath()
    {
        try
        {
            // The game's own user-data folder: StarMap's -InstancePath (the test harness's separate instance)
            // redirects it, so harness runs keep their config out of the player's Documents folder.
            var productionConfigRoot = KSA.Constants.DocumentsFolderPath;

            ThemeConfiguration.OverrideConfigDirectory = productionConfigRoot;

            ModLog.Log.Debug($"purrTTY GameMod: Production config path set to: {productionConfigRoot}");
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod: WARNING - Failed to set production config path: {ex.Message}");
            ModLog.Log.Debug("Configuration will use temporary directory and settings will not persist.");
        }
    }

    /// <summary>
    ///     Initializes the terminal controller and related components.
    ///     Guards against double initialization.
    /// </summary>
    private void InitializeTerminal()
    {
        if (_isInitialized || _isDisposed)
        {
            return;
        }

        ModLog.Log.Debug("purrTTY GameMod: Initializing terminal...");

        try
        {
            SetProductionConfigPath();
            LoadToggleHotkeyFromConfiguration();

            // Game-console shells are launchable from the menus at any time.
            GhosttySessionManagerFactory.EnsureGameShellsDiscovered();

            // All shell detection (PATH probes, `wsl --list`, /etc/shells) runs
            // once here on a background thread; the menus only read the snapshot.
            ShellMenuCache.BeginDetection();

            var themeConfig = ThemeConfiguration.Load();
            var catalog = new ThemeCatalog();

            var controller = new GhosttyTerminalController(themeConfig, catalog);
            controller.KeyboardSuppression = ConsumeKeyboardInputSuppression;
            _controller = controller;

            // Do NOT pre-open a window/session here: a shell must only ever be
            // launched in response to an explicit player action. Toggling the
            // terminal visible with no open windows opens a default-shell window
            // on demand (GhosttyTerminalController.IsVisible), and the menu
            // "New Window"/custom-shell paths open their own window with their
            // requested shell — pre-opening here stranded an unwanted default
            // (WSL2/Auto) shell alongside whatever the player actually launched.
            controller.IsVisible = _terminalVisible;

            ModLog.Log.Debug("purrTTY online");

            TerminalMenus.Toggle = ToggleTerminal;
            TerminalMenus.GetIsVisible = () => IsTerminalVisible;
            TerminalMenus.GetToggleHotkeyShortcut = () => _toggleHotkeyShortcut;
            TerminalMenus.OpenToggleHotkeySettings = RequestOpenToggleHotkeyModal;
            _themeDialog = new ThemeDialog(controller);
            TerminalMenus.OpenThemeDialog = _themeDialog.RequestOpen;
            TerminalMenus.MenuController = controller;

            _isInitialized = true;
            ModLog.Log.Debug($"purrTTY GameMod: Terminal initialized successfully. Press {_toggleHotkey.ToDisplayString()} to toggle.");
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod: Terminal initialization failed: {ex.Message}");
            DisposeResources();
            throw;
        }
    }

    /// <summary>
    ///     Toggles the terminal window visibility.
    /// </summary>
    private void ToggleTerminal()
    {
        SetTerminalVisibility(!IsTerminalVisible);
    }

    /// <summary>
    ///     Synchronizes terminal visibility across the game mod and the controller.
    /// </summary>
    /// <param name="isVisible">The desired visibility state.</param>
    private void SetTerminalVisibility(bool isVisible)
    {
        if (!_isInitialized || _isDisposed)
        {
            return;
        }

        _terminalVisible = isVisible;
        if (_controller != null)
        {
            _controller.IsVisible = isVisible;
        }

        ModLog.Log.Debug($"purrTTY GameMod: Terminal {(IsTerminalVisible ? "shown" : "hidden")}");
    }

    private void LoadToggleHotkeyFromConfiguration()
    {
        try
        {
            var config = ThemeConfiguration.Load();
            _toggleHotkey = ToggleHotkeyBinding.FromConfiguration(config);
            _draftToggleHotkey = _toggleHotkey;
            _lastCapturedToggleHotkey = _toggleHotkey;
        }
        catch (Exception ex)
        {
            _toggleHotkey = ToggleHotkeyBinding.Default;
            _draftToggleHotkey = _toggleHotkey;
            _lastCapturedToggleHotkey = _toggleHotkey;
            ModLog.Log.Debug($"purrTTY GameMod: Failed to load toggle hotkey from config, defaulting to F12. Error: {ex.Message}");
        }

        _toggleHotkeyShortcut = _toggleHotkey.ToShortcutString();
    }

    private bool IsToggleHotkeyPressed()
    {
        return _toggleHotkey.MatchesPress(ImGui.GetIO());
    }

    private void RequestOpenToggleHotkeyModal()
    {
        if (!_isInitialized || _isDisposed)
        {
            return;
        }

        _draftToggleHotkey = _toggleHotkey;
        _lastCapturedToggleHotkey = _toggleHotkey;
        _isCapturingToggleHotkey = false;
        _toggleHotkeyModalOpenRequested = true;
    }

    /// <summary>Whether the hot key window showed last frame (<c>purrtty.dialogs</c>).</summary>
    internal bool HotkeyModalVisible => _toggleHotkeyModalOpen;

    /// <summary>Whether the hot key window is waiting for a key (<c>purrtty.dialogs</c>).</summary>
    internal bool HotkeyCapturing => _isCapturingToggleHotkey;

    /// <summary>The hot key window's controls drawn last frame, in pixels from the game window's top-left.</summary>
    internal IReadOnlyDictionary<string, float2> HotkeyPoints => _hotkeyPoints;

    /// <summary>Opens or closes the hot key window from the harness (<c>purrtty.dialogs</c>).</summary>
    internal void SetHotkeyModal(bool open)
    {
        if (open)
        {
            RequestOpenToggleHotkeyModal();
        }
        else if (_toggleHotkeyModalOpen)
        {
            _hotkeyCloseRequested = true; // closed from inside the popup next frame
        }
    }

    /// <summary>
    ///     The toggle hot key window, a console modal (MSC-PHK): the current hot key with Capture and Reset, or while
    ///     capturing the keys pressed with Use This and Cancel; Save and Cancel in the footer. True while it shows.
    /// </summary>
    private bool RenderToggleHotkeyModal()
    {
        if (_toggleHotkeyModalOpenRequested)
        {
            _toggleHotkeyModalOpenRequested = false;
            _toggleHotkeyModalOpen = true;
        }

        _hotkeyPoints.Clear();
        if (!_toggleHotkeyModalOpen)
        {
            return false;
        }

        // A fixed size each frame: the body measured last frame, between the title strip and the footer.
        float em = ImGui.GetFontSize();
        float body = _hotkeyBodyHeight > 0f ? _hotkeyBodyHeight : 9f * em;
        var size = new float2(28f * em, KSA.ConsoleStyle.TitlebarHeight + KSA.ConsoleStyle.FooterHeight + body);
        if (!KSA.ConsoleStyle.BeginModal("purrtty-hotkey", "TOGGLE HOT KEY", "MSC-PHK", size))
        {
            return true;
        }

        bool save = false, cancel = _hotkeyCloseRequested;
        _hotkeyCloseRequested = false;
        KSA.ConsoleStyle.BeginBody("purrtty-hotkey-body");
        KSA.ConsoleStyle.PushWidgetStyle();
        try
        {
            if (_isCapturingToggleHotkey)
            {
                UpdateToggleHotkeyCapture();
                RenderCaptureHotkeyModalContent();
            }
            else
            {
                RenderStandardHotkeyModalContent();
                cancel = ImGui.IsKeyPressed(ImGuiKey.Escape, false);
            }

            // The content's height plus a row of breathing room under the buttons.
            _hotkeyBodyHeight = ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y + 1.5f * em;
        }
        finally
        {
            KSA.ConsoleStyle.PopWidgetStyle();
            KSA.ConsoleStyle.EndBody();
        }

        KSA.ConsoleStyle.BeginFooter();
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float cancelWidth = KSA.ConsoleWidgets.ButtonWidth("Cancel");
        float saveWidth = KSA.ConsoleWidgets.ButtonWidth("Save");
        KSA.ConsoleStyle.FooterRightAlign(cancelWidth + saveWidth + spacing);
        if (_isCapturingToggleHotkey)
        {
            ImGui.BeginDisabled();
        }

        cancel |= MeowSci.Ui.ConsoleUi.Button("Cancel", cancelWidth, id: "purrtty-hotkey-cancel");
        TrackHotkey("Cancel");
        MeowSci.Ui.ConsoleUi.SameLine();
        save = MeowSci.Ui.ConsoleUi.Button("Save", saveWidth, MeowSci.Ui.ConsoleButton.Primary, "purrtty-hotkey-save");
        TrackHotkey("Save");
        if (_isCapturingToggleHotkey)
        {
            ImGui.EndDisabled();
        }

        KSA.ConsoleStyle.EndFooter();

        if (save)
        {
            ApplyToggleHotkeySetting(_draftToggleHotkey);
            _toggleHotkeyModalOpen = false;
            ImGui.CloseCurrentPopup();
        }
        else if (cancel)
        {
            CancelToggleHotkeyModal();
            ImGui.CloseCurrentPopup();
        }

        KSA.ConsoleStyle.EndModal();
        return true;
    }

    private void CancelToggleHotkeyModal()
    {
        _draftToggleHotkey = _toggleHotkey;
        _lastCapturedToggleHotkey = _toggleHotkey;
        _isCapturingToggleHotkey = false;
        _toggleHotkeyModalOpen = false;
    }

    private void TrackHotkey(string key)
    {
        var (min, max) = MeowSci.Ui.ConsoleUi.LastControl;
        _hotkeyPoints[key] = (min + max) * 0.5f - ImGui.GetMainViewport().Pos;
    }

    private void RenderStandardHotkeyModalContent()
    {
        KSA.ConsoleWidgets.RegionHeader("Shows and hides purrTTY");
        MeowSci.Ui.ConsoleUi.Gap();
        MeowSci.Ui.ConsoleUi.Readout("Hot Key", GetCurrentHotkeyDisplay());
        MeowSci.Ui.ConsoleUi.Gap();
        MeowSci.Ui.ConsoleUi.Gap();

        float half = MeowSci.Ui.ConsoleUi.ButtonColumn(2);
        if (MeowSci.Ui.ConsoleUi.Button("Capture", half, MeowSci.Ui.ConsoleButton.Primary, "purrtty-capture-hotkey"))
        {
            _isCapturingToggleHotkey = true;
            _lastCapturedToggleHotkey = null;
        }

        TrackHotkey("Capture");
        KSA.ConsoleWidgets.ItemTooltip("Then press the key, with any modifiers.");
        MeowSci.Ui.ConsoleUi.SameLine();
        if (MeowSci.Ui.ConsoleUi.Button("Reset to Default", half, id: "purrtty-reset-hotkey"))
        {
            _draftToggleHotkey = ToggleHotkeyBinding.Default;
            _lastCapturedToggleHotkey = ToggleHotkeyBinding.Default;
        }

        TrackHotkey("Reset");
    }

    private void RenderCaptureHotkeyModalContent()
    {
        KSA.ConsoleWidgets.RegionHeader("Press the new hot key");
        MeowSci.Ui.ConsoleUi.Gap();
        MeowSci.Ui.ConsoleUi.Readout("Pressed", GetCaptureHotkeyDisplay());
        MeowSci.Ui.ConsoleUi.Gap();
        MeowSci.Ui.ConsoleUi.Gap();

        float half = MeowSci.Ui.ConsoleUi.ButtonColumn(2);
        bool hasCapturedHotkey = _lastCapturedToggleHotkey.HasValue;
        if (!hasCapturedHotkey)
        {
            ImGui.BeginDisabled();
        }

        if (MeowSci.Ui.ConsoleUi.Button("Use This", half, MeowSci.Ui.ConsoleButton.Primary, "purrtty-use-captured-hotkey") &&
            _lastCapturedToggleHotkey is ToggleHotkeyBinding capturedHotkey)
        {
            _draftToggleHotkey = capturedHotkey;
            _isCapturingToggleHotkey = false;
        }

        TrackHotkey("UseThis");
        if (!hasCapturedHotkey)
        {
            ImGui.EndDisabled();
        }

        MeowSci.Ui.ConsoleUi.SameLine();
        if (MeowSci.Ui.ConsoleUi.Button("Stop", half, id: "purrtty-cancel-capture-hotkey"))
        {
            _isCapturingToggleHotkey = false;
        }

        TrackHotkey("Stop");
    }

    private string GetCurrentHotkeyDisplay()
    {
        return _draftToggleHotkey.IsDefault
            ? $"{_draftToggleHotkey.ToDisplayString()} (default)"
            : _draftToggleHotkey.ToDisplayString();
    }

    private string GetCaptureHotkeyDisplay()
    {
        if (_lastCapturedToggleHotkey is ToggleHotkeyBinding capturedHotkey)
        {
            return capturedHotkey.ToDisplayString();
        }

        var io = ImGui.GetIO();
        var modifierParts = new List<string>(4);

        if (io.KeyCtrl)
        {
            modifierParts.Add("Ctrl");
        }

        if (io.KeyShift)
        {
            modifierParts.Add("Shift");
        }

        if (io.KeyAlt)
        {
            modifierParts.Add("Alt");
        }

        if (ImGuiHotkeyHelpers.GetSuperModifier(io))
        {
            modifierParts.Add("Super");
        }

        return modifierParts.Count == 0
            ? "Waiting for key press..."
            : $"{string.Join(" + ", modifierParts)} + ...";
    }

    private void UpdateToggleHotkeyCapture()
    {
        var io = ImGui.GetIO();
        bool super = ImGuiHotkeyHelpers.GetSuperModifier(io);

        foreach (ImGuiKey key in ToggleHotkeyBinding.CapturableKeys)
        {
            if (!ImGui.IsKeyPressed(key))
            {
                continue;
            }

            _lastCapturedToggleHotkey = new ToggleHotkeyBinding(
                key,
                io.KeyShift,
                io.KeyCtrl,
                io.KeyAlt,
                super);
            break;
        }
    }

    private void ApplyToggleHotkeySetting(ToggleHotkeyBinding binding)
    {
        _toggleHotkey = binding;
        _toggleHotkeyShortcut = binding.ToShortcutString();
        _draftToggleHotkey = binding;

        try
        {
            // Use the controller's live configuration instance so a later display
            // settings save does not clobber the new hotkey with stale values.
            var config = _controller?.Configuration ?? ThemeConfiguration.Load();
            _toggleHotkey.WriteToConfiguration(config);
            config.Save();
            ModLog.Log.Debug($"purrTTY GameMod: Toggle hotkey updated to {_toggleHotkey.ToDisplayString()}");
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod: Failed to persist toggle hotkey: {ex.Message}");
        }
    }

    private bool ConsumeKeyboardInputSuppression()
    {
        if (!_suppressNextTerminalKeyboardInputFrame)
        {
            return false;
        }

        _suppressNextTerminalKeyboardInputFrame = false;
        return true;
    }

    /// <summary>
    ///     Disposes all resources and cleans up.
    ///     Guards against double disposal.
    /// </summary>
    private void DisposeResources()
    {
        if (_isDisposed)
        {
            return;
        }

        ModLog.Log.Debug("purrTTY GameMod: Disposing resources...");

        try
        {
            // Dispose in reverse construction order: the in-world subsystem (built
            // after the controller in OnFullyLoaded) owns GPU resources and goes first.
            _inWorld?.Dispose();
            _inWorld = null;

            // Dispose components (the controller disposes its windows, whose session
            // managers handle process cleanup)
            _controller?.Dispose();
            _controller = null;

            // The mod unloads at game shutdown, after the game destroyed the Vulkan device:
            // drop the grid renderer without touching it, then free the font engine (CPU only).
            TerminalGpu.Shutdown(freeGpu: false);
            TerminalText.Shutdown();

            TerminalMenus.Toggle = null;
            TerminalMenus.GetIsVisible = null;
            TerminalMenus.GetToggleHotkeyShortcut = null;
            TerminalMenus.OpenToggleHotkeySettings = null;
            TerminalMenus.OpenThemeDialog = null;
            TerminalMenus.MenuController = null;
            _themeDialog = null;
            TerminalMenus.OpenInWorldManager = null;
            TerminalMenus.OpenScreenTerminalCreator = null;
            TerminalMenus.OpenLayoutManager = null;
            _layoutUi = null;
            _layoutManager = null;

            _isInitialized = false;
            _isDisposed = true;

            ModLog.Log.Debug("purrTTY GameMod: Resources disposed successfully");
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY GameMod: Error during resource disposal: {ex.Message}");
        }
    }
}
