using Brutal.ImGuiApi;
using Brutal.VulkanApi;
using KSA;
using purrTTY.Display.Configuration;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Theming;
using purrTTY.GameMod.InWorld.Display;
using purrTTY.GameMod.InWorld.Settings;
using purrTTY.GameMod.InWorld.UI;
using purrTTY.Logging;
using float2 = Brutal.Numerics.float2;

namespace purrTTY.GameMod.InWorld;

/// <summary>
///     Coordinator for the in-world terminal feature: it owns N
///     <see cref="InWorldTerminalInstance"/>s (each a dedicated shell whose TerminalKit grid is
///     drawn straight into the 3D scene on a world-space panel), arbitrates which one
///     holds input focus, ticks every instance each frame, and exposes the
///     static seams the render postfix + game-key gate read.
///     <para>
///         Instances are created/removed via the <see cref="InWorldManagerUI"/> and
///         are session-only (not persisted). A part-mode instance is focused by
///         clicking its quad (nearest hit wins); a billboard is focused from the
///         manager list. <see cref="Initialize"/> is cheap (no GPU); the dev gate
///         (PURRTTY_INWORLD) auto-creates one default instance on the first frame.
///     </para>
/// </summary>
public sealed class InWorldTerminalManager : IDisposable
{
    // Frames between closing an instance and disposing it (closing its shell). Its grid buffers are
    // retired to the shared TerminalKit renderer, which frees them only once no frame in flight
    // uses them, so no device wait is needed here.
    internal const int TeardownDelayFrames = 2;

    private readonly List<InWorldTerminalInstance> _instances = new();
    private readonly List<(InWorldTerminalInstance Instance, int FramesLeft)> _pendingTeardown = new();
    private ThemeConfiguration? _config;
    private ThemeCatalog? _catalog;
    private InWorldManagerUI? _ui;
    private InWorldTerminalInstance? _focused;
    private bool _pendingDefault;
    private bool _disposed;

    /// <summary>
    ///     Read by the <c>SuperMeshRenderSystem.RenderMainPass</c> postfix to decide
    ///     whether to draw any quad (true while ≥1 instance is live). Flipped on the
    ///     main thread (the same thread the postfix runs on), so no synchronization is
    ///     needed; cleared before GPU teardown so an in-flight postfix can't touch
    ///     freed handles.
    /// </summary>
    public static bool Active;

    /// <summary>The live coordinator the render postfix reaches the instances through.</summary>
    public static InWorldTerminalManager? Instance { get; private set; }

    /// <summary>
    ///     Whether an in-world terminal currently owns keyboard input. Read by the
    ///     game-key gate (Patch01) + the hotkey guard so typing at a quad never leaks
    ///     to vehicle/camera controls. Computed from the focused instance; main-thread
    ///     only.
    /// </summary>
    public static bool IsInputFocused => Instance?._focused != null;

    // ImGui frame in which OnAfterGui (the StarMap GUI pass) last ran; see TickInput.
    private int _afterGuiFrame = -1;

    /// <summary>True while any in-world terminal is live.</summary>
    public bool IsActive => Active;

    /// <summary>The live instances (read by the manager UI + render postfix).</summary>
    public IReadOnlyList<InWorldTerminalInstance> Instances => _instances;

    /// <summary>Shared theme config (used by the manager UI's shell/theme pickers).</summary>
    public ThemeConfiguration? Config => _config;

    /// <summary>Shared theme catalog (used by the manager UI's theme picker).</summary>
    public ThemeCatalog? Catalog => _catalog;

    /// <summary>
    ///     Stores the shared config/catalog and builds the manager UI. Cheap: no GPU
    ///     work happens here. The dev gate defers creating one default instance to the
    ///     first <see cref="OnAfterGui"/>, once the game is running. Call from <c>OnFullyLoaded</c>.
    /// </summary>
    public void Initialize(ThemeConfiguration config, ThemeCatalog catalog)
    {
        _config = config;
        _catalog = catalog;
        _ui = new InWorldManagerUI(this);
        Instance = this;

        if (IsDevGateEnabled())
        {
            _pendingDefault = true;
        }
    }

    /// <summary>Menu action: open the in-world terminal manager dialog.</summary>
    public void OpenManager() => _ui?.RequestOpen();

    /// <summary>Opens the Create In-Game Terminal window (a terminal on a purrTTY screen part).</summary>
    public void OpenScreenTerminalCreator() => _ui?.RequestOpenScreenTerminal();

    /// <summary>
    ///     Builds a new in-world terminal from <paramref name="record"/> (assigning a
    ///     registry-unique name first) and starts drawing it. Returns the instance, or
    ///     null on build failure (logged; never crashes the game). Main thread.
    /// </summary>
    public InWorldTerminalInstance? Create(InWorldTerminalRecord record)
    {
        if (_disposed || _config == null || _catalog == null)
        {
            return null;
        }

        record.Name = TerminalTargetRegistry.SuggestUniqueName(
            string.IsNullOrWhiteSpace(record.Name) ? "In-World" : record.Name);

        try
        {
            var instance = new InWorldTerminalInstance(_config, _catalog, record);
            _instances.Add(instance);
            Active = true;
            ModLog.Log.Debug($"purrTTY in-world: created '{record.Name}' ({record.Mode}, {record.Cols}x{record.Rows})");
            return instance;
        }
        catch (Exception ex)
        {
            ModLog.Log.Error($"purrTTY in-world: create failed\n{ex}");
            return null;
        }
    }

    /// <summary>
    ///     Closes one in-world terminal: stops drawing it and drops it from the
    ///     registry immediately, and disposes it a few frames later in
    ///     <see cref="ProcessPendingTeardown"/>. Its grid buffers are safe either way:
    ///     TerminalKit retires them to the renderer, which frees them only once the frames
    ///     that may still read them have completed.
    /// </summary>
    public void Remove(InWorldTerminalInstance instance)
    {
        if (!_instances.Remove(instance))
        {
            return; // already detached
        }

        if (ReferenceEquals(_focused, instance))
        {
            _focused = null;
        }

        instance.HasFocus = false;
        instance.UnregisterNow();
        _pendingTeardown.Add((instance, TeardownDelayFrames));

        if (_instances.Count == 0)
        {
            Active = false;
        }
    }

    /// <summary>Gives input focus to a specific instance (the manager list's billboard focus path).</summary>
    public void Focus(InWorldTerminalInstance? instance) => _focused = instance;

    /// <summary>
    ///     Replaces an existing in-world terminal with one rebuilt from
    ///     <paramref name="newRecord"/> — used when a change needs the whole instance
    ///     regenerated (a different shell; a grid resize is live via
    ///     <see cref="InWorldTerminalInstance.TrySetGridSize"/>). The name and
    ///     focus carry over; the shell session restarts. The old instance's GPU
    ///     resources are released via the deferred-teardown path.
    /// </summary>
    public InWorldTerminalInstance? Recreate(InWorldTerminalInstance old, InWorldTerminalRecord newRecord)
    {
        if (_disposed)
        {
            return null;
        }

        newRecord.Name = old.Name; // preserve identity (Create re-uses the freed name)
        bool wasFocused = ReferenceEquals(_focused, old);

        Remove(old); // unregisters the old name now; defers the old GPU free
        var created = Create(newRecord);
        if (created != null && wasFocused)
        {
            _focused = created;
        }

        return created;
    }

    /// <summary>
    ///     Appends every live instance's quad draw to the scene-pass command buffer.
    ///     A per-instance draw failure retires only that instance (the coordinator
    ///     prunes it next frame) rather than disabling all. Called from the render
    ///     postfix (which guards on <see cref="Active"/>).
    /// </summary>
    public void RecordDrawAll(CommandBuffer commandBuffer, VkFormat colorFormat, VkFormat depthFormat, VkSampleCountFlags samples)
    {
        for (int i = 0; i < _instances.Count; i++)
        {
            var instance = _instances[i];
            if (instance.IsFailed)
            {
                continue;
            }

            try
            {
                instance.RecordDraw(commandBuffer, colorFormat, depthFormat, samples);
            }
            catch (Exception ex)
            {
                instance.MarkFailed();
                ModLog.Log.Error($"purrTTY in-world: quad draw failed for '{instance.Name}', retiring it ({ex.Message})");
            }
        }
    }

    /// <summary>
    ///     Per frame on the main thread (StarMap <c>OnAfterGui</c>, so not while the game UI
    ///     is hidden): draws the manager UI, processes a deferred dev-gate create and prunes
    ///     failed instances. Focus and input run in <see cref="TickInput"/>, which
    ///     <see cref="Patches.InWorldInputPatch"/> calls every frame, the UI hidden (F2) or not:
    ///     the panels are part of the scene, so clicking and typing into them must not depend on
    ///     the HUD. Only if that patch did not apply does this method call it instead. The
    ///     instances tick in <see cref="OnFrame"/>.
    /// </summary>
    public void OnAfterGui(double dt)
    {
        _afterGuiFrame = ImGui.GetFrameCount();

        // Free any instances whose deferred teardown has come due (closed/retired in
        // a prior frame) before the UI can queue more this frame.
        ProcessPendingTeardown();

        // Manager UI renders in the main context — available even with no instances.
        _ui?.Draw();

        // Deferred dev-gate default.
        if (_pendingDefault)
        {
            _pendingDefault = false;
            Create(new InWorldTerminalRecord { Name = "In-World" });
        }

        PruneRetired();

        if (!Patches.InWorldInputPatch.Applied)
        {
            TickInput();
        }
    }

    /// <summary>
    ///     Click-to-focus and keyboard/mouse forwarding for the in-world panels, once per frame
    ///     inside the game's ImGui frame (its IO is valid only there). Called by
    ///     <see cref="Patches.InWorldInputPatch"/> whether or not the game UI is shown.
    /// </summary>
    public void TickInput()
    {
        if (!Active || _instances.Count == 0)
        {
            return;
        }

        // Mutually exclusive with 2D-window focus: if a 2D terminal owns the keyboard
        // this frame, no quad does (prevents double-input). The 2D windows are drawn in
        // the same StarMap GUI pass as OnAfterGui, which KSA skips while the game UI is
        // hidden (F2): their focus flag is then stale and is ignored. Keying this on that
        // pass, not on Program.DrawUI, keeps it right when a mod such as Unscience's
        // "You Didn't See Anything" runs the GUI pass with the UI hidden.
        if (_afterGuiFrame == ImGui.GetFrameCount() && (GhosttyTerminalController.IsAnyTerminalActive || PtyWindow.IsAnyFocused))
        {
            _focused = null;
        }

        // Click-to-focus: nearest part-mode quad under the cursor.
        TickPicker();

        var focused = _focused;
        var io = ImGui.GetIO();

        if (focused != null && !io.WantTextInput)
        {
            // Shared encoder (a PTY panel tags its keys with its view); no suppression /
            // blink-reset needed for the quad.
            focused.Content.ProcessKeyboard(io);
        }

        // App-mouse: map the cursor's quad hit to a cell and forward press/drag/wheel
        // so in-world TUIs (vim, htop) respond to clicks. Part mode, plus billboards that
        // opted into click-to-focus (both are ego-space ray-pickable).
        if (focused != null && IsClickPickable(focused))
        {
            // KSA 5402 dropped the per-frame `Cursor.InputRay`; the ray is now derived on
            // demand per viewport. Quads are placed with the main camera, so pick against
            // the main viewport's ray.
            float2? hitUv = null;
            if (focused.TryRaycast(Cursor.GetEgoRay(Program.MainViewport), out _, out float2 uv))
            {
                hitUv = uv;
            }

            focused.Content.ProcessMouse(hitUv, io);
        }

        // Only the focused instance shows a focused (solid) cursor.
        for (int i = 0; i < _instances.Count; i++)
        {
            _instances[i].HasFocus = ReferenceEquals(_instances[i], focused);
        }

    }

    /// <summary>
    ///     Every game frame (StarMap <c>AfterOnFrame</c>, which also runs while the game UI is hidden,
    ///     unlike <see cref="OnAfterGui"/>): ticks each instance's shell and rebuilds the grid rows
    ///     that changed, so the panels stay live with the UI hidden.
    /// </summary>
    public void OnFrame(double dt)
    {
        for (int i = 0; i < _instances.Count; i++)
        {
            var instance = _instances[i];
            if (instance.IsFailed)
            {
                continue;
            }

            try
            {
                instance.Frame(dt);
            }
            catch (Exception ex)
            {
                instance.MarkFailed();
                ModLog.Log.Error($"purrTTY in-world: per-frame update failed for '{instance.Name}', retiring it ({ex.Message})");
            }
        }
    }

    /// <summary>
    ///     Click-to-focus over the pickable quads: ray-tests each, focuses the nearest
    ///     hit; a click in empty world space (not over an ImGui widget) clears focus.
    ///     Part-mode quads are always pickable; a billboard participates only when its
    ///     <see cref="InWorldTerminalRecord.BillboardClickToFocus"/> toggle is on (else it
    ///     is focus-from-menu only). Escape is deliberately NOT a release key — it must
    ///     reach the shell.
    /// </summary>
    private void TickPicker()
    {
        if (!ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            return;
        }

        InWorldTerminalInstance? nearest = null;
        double nearestT = double.MaxValue;
        Ray inputRay = Cursor.GetEgoRay(Program.MainViewport);
        for (int i = 0; i < _instances.Count; i++)
        {
            var instance = _instances[i];
            if (instance.IsFailed || !IsClickPickable(instance))
            {
                continue;
            }

            if (instance.TryRaycast(inputRay, out double t, out _) && t < nearestT)
            {
                nearestT = t;
                nearest = instance;
            }
        }

        if (nearest != null)
        {
            _focused = nearest;
        }
        else if (!ImGui.GetIO().WantCaptureMouse)
        {
            _focused = null;
        }
    }

    // Whether an instance participates in ego-space ray picking (click-to-focus +
    // app-mouse forwarding): part mode always; a billboard only when it opted in.
    private static bool IsClickPickable(InWorldTerminalInstance instance)
        => !instance.IsBillboard || instance.Record.BillboardClickToFocus;

    // Retires failed instances and those whose CloseOnExit shell has ended (the
    // renderer closed the session in the previous frame's tick and has kept the last
    // texture since). Both go through Remove: detach now, free the GPU two frames later.
    private void PruneRetired()
    {
        for (int i = _instances.Count - 1; i >= 0; i--)
        {
            var instance = _instances[i];
            if (instance.IsFailed)
            {
                Remove(instance);
            }
            else if (instance.Content is { SessionEnded: true })
            {
                ModLog.Log.Debug($"purrTTY in-world: '{instance.Name}' closed, its process exited (CloseOnExit)");
                Remove(instance);
            }
        }
    }

    /// <summary>
    ///     Disposes instances whose deferred-teardown delay has elapsed.
    /// </summary>
    private void ProcessPendingTeardown()
    {
        if (_pendingTeardown.Count == 0)
        {
            return;
        }

        for (int i = _pendingTeardown.Count - 1; i >= 0; i--)
        {
            var (instance, framesLeft) = _pendingTeardown[i];
            framesLeft--;
            if (framesLeft > 0)
            {
                _pendingTeardown[i] = (instance, framesLeft);
                continue;
            }

            instance.Dispose();
            _pendingTeardown.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        Active = false;
        _focused = null;
        Instance = null;

        // The mod only unloads at game shutdown, by which point the game has already
        // destroyed the Vulkan device — calling WaitIdle / Destroy* on it faults with
        // an AccessViolationException (a corrupted-state exception that managed
        // try/catch cannot trap). So we do NOT free GPU resources here: the process is
        // exiting and the driver/OS reclaims the VRAM. We still close each shell
        // session (device-free) to avoid orphaned child processes. Mid-session closes
        // (ProcessPendingTeardown) free their grid buffers through the renderer's
        // retire queue instead.
        for (int i = 0; i < _instances.Count; i++)
        {
            _instances[i].Dispose(freeGpu: false);
        }

        _instances.Clear();

        for (int i = 0; i < _pendingTeardown.Count; i++)
        {
            _pendingTeardown[i].Instance.Dispose(freeGpu: false);
        }

        _pendingTeardown.Clear();
    }

    // Dev convenience: auto-create one default in-world terminal on load when
    // PURRTTY_INWORLD is set. The manager dialog is the user-facing path.
    private static bool IsDevGateEnabled()
    {
        var v = Environment.GetEnvironmentVariable("PURRTTY_INWORLD");
        return !string.IsNullOrEmpty(v) &&
               (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
    }
}
