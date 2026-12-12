using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;
using purrTTY.Core.Terminal;
using purrTTY.CustomShells;
using purrTTY.Display.Configuration;
using purrTTY.Display.Ghostty;
using purrTTY.GameMod.InWorld.Settings;
using purrTTY.GameMod.UI;

namespace purrTTY.GameMod.InWorld.UI;

/// <summary>
///     The in-world terminal windows in the game's console style. The manager (MSC-PIW) has two tabs: TERMINALS lists
///     the live in-world terminals (Focus, Configure, Destroy) and NEW creates one (name, shell, startup command, grid,
///     theme, anchor). Configure opens a <b>separate</b> window per terminal (MSC-PCF; several can be open) with a
///     TERMINAL tab (rename, theme, live grid resize, the three opacities) and a PLACEMENT tab (anchor geometry). Theme,
///     opacity, placement and rename edits are live, and a size change resizes the grid in place: the shell reflows
///     through a PTY resize, no restart. Renders in the <b>main</b> ImGui context.
/// </summary>
public sealed partial class InWorldManagerUI
{
    private static readonly string[] ManagerTabs = ["TERMINALS", "NEW"];
    private static readonly string[] ConfigTabs = ["TERMINAL", "PLACEMENT"];
    private static readonly string[] AnchorModes = ["PART", "CAMERA"];

    private readonly InWorldTerminalManager _manager;
    private readonly StartupCommandHistory _startupHistory = new();
    private readonly ConsoleDialog _dialog = new("inworld", "purrTTY.InWorld", "IN-WORLD TERMINALS", "MSC-PIW", 30f, 30f, 0.38f, 0.10f, 10f);

    private readonly ImInputString _nameInput = new(64);
    private readonly ImInputString _startupCommandInput = new(512);
    private readonly ImInputString _startupHistoryFilter = new(64);
    private readonly ImInputString _shellFilter = new(64);
    private readonly ImInputString _themeFilter = new(64);
    private readonly ImInputString _vehicleFilter = new(64);
    private readonly ImInputString _partFilter = new(64);
    private readonly ImInputString _subPartFilter = new(64);

    private int _draftCols = 100;
    private int _draftRows = 30;
    private string _draftMode = InWorldTerminalRecord.ModePart;
    private string _draftVehicleId = "";
    private string _draftPartId = "";
    private int _draftPartIndex;
    private string _draftSubPartId = "";
    private (string Label, ProcessLaunchOptions Options)? _draftShell;
    private string? _draftThemeName;
    private string? _createError;
    private string? _status;

    // One open configure window per terminal (multiple can be edited simultaneously).
    private readonly List<ConfigWindow> _configWindows = new();
    private int _nextConfigId = 1;

    public InWorldManagerUI(InWorldTerminalManager manager) => _manager = manager;

    /// <summary>The manager's shell (for <c>purrtty.dialogs</c>).</summary>
    internal ConsoleDialog Dialog => _dialog;

    /// <summary>Shows (and brings to front) the manager window (from the menu), on TERMINALS when there are any.</summary>
    public void RequestOpen(int? tab = null)
    {
        _dialog.Open(tab ?? (_manager.Instances.Count > 0 ? 0 : 1));
        _createError = null;
        _status = null;
    }

    /// <summary>Opens the configure window of the in-world terminal named <paramref name="name"/>; false if none.</summary>
    internal bool OpenConfig(string name, int? tab = null)
    {
        foreach (var instance in _manager.Instances)
        {
            if (instance.Name == name)
            {
                var w = OpenConfig(instance);
                if (tab is { } t)
                {
                    w.Dialog.Open(t);
                }

                return true;
            }
        }

        return false;
    }

    /// <summary>The configure windows' shells (for <c>purrtty.dialogs</c>).</summary>
    internal IEnumerable<ConsoleDialog> ConfigDialogs => _configWindows.Select(w => w.Dialog);

    /// <summary>
    ///     Draws the manager (a non-modal, movable window) and any open per-terminal
    ///     configure windows every frame from the main context. The configure windows are
    ///     independent of the manager's visibility, so closing the manager leaves them up.
    /// </summary>
    public void Draw()
    {
        DrawManagerWindow();
        DrawScreenTerminalWindow();
        DrawConfigWindows();
    }

    private void DrawManagerWindow()
    {
        if (!_dialog.Begin())
        {
            return;
        }

        try
        {
            _dialog.DrawTabs(ManagerTabs);
            if (_dialog.Tab == 1)
            {
                DrawCreateForm();
            }
            else
            {
                DrawInstanceList();
            }
        }
        finally
        {
            _dialog.EndBody();
        }

        _dialog.Footer(_status);
        _dialog.End();
    }

    private void DrawInstanceList()
    {
        var instances = _manager.Instances;
        ConsoleUi.Section($"In-World Terminals ({instances.Count})", first: true);
        if (instances.Count == 0)
        {
            ConsoleUi.Hint("None yet. Create one on the NEW tab.");
            return;
        }

        // Destroying mutates the live instance list; apply after the loop.
        InWorldTerminalInstance? destroy = null;
        for (int i = 0; i < instances.Count; i++)
        {
            var instance = instances[i];
            var r = instance.Record;
            if (i > 0)
            {
                ConsoleUi.Gap();
            }

            string where = r.IsBillboard ? "camera" : "part";
            ConsoleUi.Readout(instance.HasFocus ? $"{instance.Name}  (focused)" : instance.Name, $"{r.Cols} x {r.Rows}, {where}");
            float column = ConsoleUi.ButtonColumn(3);
            if (ConsoleUi.Button("Focus", column, id: $"iw-focus-{i}"))
            {
                _manager.Focus(instance);
            }

            _dialog.TrackLast($"Focus{i}");
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("Configure", column, ConsoleButton.Primary, $"iw-config-{i}"))
            {
                OpenConfig(instance);
            }

            _dialog.TrackLast($"Configure{i}");
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("Destroy", column, ConsoleButton.Danger, $"iw-destroy-{i}"))
            {
                destroy = instance;
            }

            _dialog.TrackLast($"Destroy{i}");
        }

        if (destroy != null)
        {
            _status = $"Destroyed '{destroy.Name}'.";
            _manager.Remove(destroy);
            _dialog.Refit();
        }
    }

    private void DrawCreateForm()
    {
        var shells = BuildShellList();
        var shellItems = new List<(string Key, string Label)>(shells.Count);
        for (int i = 0; i < shells.Count; i++)
        {
            shellItems.Add((i.ToString(), shells[i].Label));
        }

        ConsoleUi.Section("Terminal", first: true);
        ConsoleUi.TextRow("Name", "iw-name", _nameInput);
        _dialog.TrackLast("Name");

        if (ConsoleForms.FilterComboRow("Shell", "iw-shell", _draftShell?.Label ?? "Default Shell", _shellFilter, shellItems,
                out string? shellKey)
            && shellKey != null && int.TryParse(shellKey, out int shellIdx) && shellIdx < shells.Count)
        {
            _draftShell = shells[shellIdx];
        }

        // Optional command typed into the shell once it starts (e.g. a gatOS flight-computer TUI).
        DrawStartupCommandInput(_startupCommandInput, _startupHistoryFilter, "iw-startup");
        DrawThemePicker("iw-create-theme", ref _draftThemeName, _themeFilter);
        ConsoleUi.DragIntRow("Columns", "iw-cols", ref _draftCols, 8, 400, 0.5f);
        ConsoleUi.DragIntRow("Rows", "iw-rows", ref _draftRows, 4, 200, 0.5f);

        ConsoleUi.Section("Anchor");
        int mode = _draftMode == InWorldTerminalRecord.ModeBillboard ? 1 : 0;
        int pickedMode = ConsoleForms.SegmentedRow("Follows", "iw-mode", AnchorModes, mode);
        if (pickedMode != mode)
        {
            _draftMode = pickedMode == 1 ? InWorldTerminalRecord.ModeBillboard : InWorldTerminalRecord.ModePart;
            _dialog.Refit();
        }

        _dialog.Track("Mode", ConsoleForms.LastControl.Min, ConsoleForms.LastControl.Max);
        ConsoleUi.Gap();

        // Part mode: pick the anchor vehicle + part at creation time.
        if (_draftMode == InWorldTerminalRecord.ModePart)
        {
            DrawVehiclePartPicker(_draftVehicleId, _draftPartId, _draftPartIndex, _draftSubPartId,
                v => _draftVehicleId = v, (p, i) => (_draftPartId, _draftPartIndex) = (p, i),
                sp => _draftSubPartId = sp, onScreen: null);
        }
        else
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint("Floats in front of the camera. Place it in Configure once it exists.");
        }

        string name = _nameInput.ToString().Trim();
        bool canCreate = name.Length > 0 && TerminalTargetRegistry.IsNameAvailable(name);

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (!canCreate)
        {
            ImGui.BeginDisabled();
        }

        if (ConsoleUi.Button("Create Terminal", ConsoleUi.FullWidth, ConsoleButton.Primary, "iw-create") && canCreate)
        {
            CreateFromDraft(name);
        }

        _dialog.TrackLast("Create");
        if (!canCreate)
        {
            ImGui.EndDisabled();
        }

        if (name.Length > 0 && !TerminalTargetRegistry.IsNameAvailable(name))
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning($"A terminal named '{name}' already exists.");
        }

        if (!string.IsNullOrEmpty(_createError))
        {
            ConsoleUi.Gap();
            ConsoleUi.Error(_createError);
        }
    }

    // ---- Per-terminal configure windows ----

    /// <summary>Opens (or re-focuses) the configure window for an instance.</summary>
    private ConfigWindow OpenConfig(InWorldTerminalInstance instance)
    {
        for (int i = 0; i < _configWindows.Count; i++)
        {
            if (ReferenceEquals(_configWindows[i].Instance, instance))
            {
                _configWindows[i].Dialog.Open();
                return _configWindows[i];
            }
        }

        var window = new ConfigWindow(instance, _nextConfigId++);
        _configWindows.Add(window);
        return window;
    }

    private void DrawConfigWindows()
    {
        // Drop windows the player closed, or whose instance was destroyed/retired.
        for (int i = _configWindows.Count - 1; i >= 0; i--)
        {
            var w = _configWindows[i];
            if (!w.Dialog.Visible || w.Instance.IsFailed || !InstanceIsLive(w.Instance))
            {
                ConsoleDialog.Forget(w.Dialog);
                _configWindows.RemoveAt(i);
            }
        }

        for (int i = 0; i < _configWindows.Count; i++)
        {
            DrawConfigWindow(_configWindows[i]);
        }
    }

    private void DrawConfigWindow(ConfigWindow w)
    {
        var instance = w.Instance;
        var dialog = w.Dialog;
        dialog.ContextTag = instance.Name;
        if (!dialog.Begin())
        {
            return;
        }

        bool destroy = false;
        try
        {
            dialog.DrawTabs(ConfigTabs);
            if (dialog.Tab == 1)
            {
                if (instance.Record.IsBillboard)
                {
                    DrawBillboardForm(instance.Record, dialog);
                }
                else
                {
                    DrawPartForm(instance.Record, dialog);
                }
            }
            else
            {
                DrawConfigureSection(w);
            }

            ConsoleUi.Gap();
            ConsoleUi.Gap();
            ConsoleUi.Gap();
            if (ConsoleUi.Button("Destroy Terminal", ConsoleUi.FullWidth, ConsoleButton.Danger, $"iw-cfg-destroy-{w.Id}"))
            {
                destroy = true;
            }

            dialog.TrackLast("Destroy");
            ConsoleWidgets.ItemTooltip("Closes its shell and removes it.");
        }
        finally
        {
            dialog.EndBody();
        }

        dialog.Footer(w.NameError ?? "Changes apply live", w.NameError != null);
        dialog.End();
        if (destroy)
        {
            _manager.Remove(instance);
            dialog.Close();
        }
    }

    // TERMINAL tab: rename + theme + live grid size + the three live opacities.
    private void DrawConfigureSection(ConfigWindow w)
    {
        var instance = w.Instance;
        var r = instance.Record;
        var dialog = w.Dialog;

        ConsoleUi.Section("Terminal", first: true);

        // Name: applied on commit (Enter / focus loss); reverts on collision.
        ConsoleUi.TextRow("Name", $"iw-cfg-name-{w.Id}", w.NameInput, "Applied when you press Enter or click away.");
        if (ConsoleUi.LastReleased)
        {
            CommitRename(w);
        }

        dialog.TrackLast("Name");

        // Theme: applied live (colours and font; the grid rebuilds).
        string? themeName = r.ThemeName;
        if (DrawThemePicker($"iw-cfg-theme-{w.Id}", ref themeName, _themeFilter) && themeName != null
            && _manager.Catalog?.Find(themeName) is { } def)
        {
            instance.ApplyTheme(def);
        }

        ConsoleUi.Section("Grid");
        ConsoleUi.DragIntRow("Columns", $"iw-cfg-cols-{w.Id}", ref w.ResizeCols, 8, 400, 0.5f);
        dialog.TrackLast("Columns");
        ConsoleUi.DragIntRow("Rows", $"iw-cfg-rows-{w.Id}", ref w.ResizeRows, 4, 200, 0.5f);
        dialog.TrackLast("Rows");

        bool sizeChanged = w.ResizeCols != r.Cols || w.ResizeRows != r.Rows;
        ConsoleUi.Gap();
        if (!sizeChanged)
        {
            ImGui.BeginDisabled();
        }

        if (ConsoleUi.Button(sizeChanged ? $"Resize to {w.ResizeCols} x {w.ResizeRows}" : "Resize",
                ConsoleUi.FullWidth, ConsoleButton.Primary, $"iw-cfg-resize-{w.Id}") && sizeChanged)
        {
            if (instance.TrySetGridSize(w.ResizeCols, w.ResizeRows))
            {
                // Live in-place resize (shell reflows). TrySetGridSize clamped and
                // committed to the record; sync the drafts so the button disables.
                w.ResizeCols = r.Cols;
                w.ResizeRows = r.Rows;
            }
            else
            {
                // Instance can't resize (disposed/failed): fall back to a rebuild.
                var newRecord = r.Clone();
                newRecord.Cols = Math.Clamp(w.ResizeCols, 8, 400);
                newRecord.Rows = Math.Clamp(w.ResizeRows, 4, 200);
                var created = _manager.Recreate(instance, newRecord);
                if (created != null)
                {
                    w.Rebind(created);
                }
            }
        }

        dialog.TrackLast("Resize");
        if (!sizeChanged)
        {
            ImGui.EndDisabled();
        }

        // Opacity: live; the grid is blended over the 3D scene with these alphas (Background is the see-through,
        // Text and Cell Background dim the characters and cell backgrounds). Not saved unless captured into a theme.
        ConsoleUi.Section("Opacity");
        float bg = instance.BackgroundOpacity;
        float fg = instance.ForegroundOpacity;
        float cell = instance.CellBackgroundOpacity;
        bool changed = ConsoleUi.PercentRow("Background", $"iw-cfg-op-bg-{w.Id}", ref bg, "Lower shows the world through the panel.");
        changed |= ConsoleUi.PercentRow("Text", $"iw-cfg-op-fg-{w.Id}", ref fg);
        changed |= ConsoleUi.PercentRow("Cell Background", $"iw-cfg-op-cell-{w.Id}", ref cell);
        if (changed)
        {
            instance.SetOpacities(bg, fg, cell);
        }
    }

    // Commits the configure window's edited name to its instance (live rename). Blank or
    // colliding names revert the buffer and surface a warning; a no-op match clears it.
    private static void CommitRename(ConfigWindow w)
    {
        string newName = w.NameInput.ToString().Trim();
        if (newName.Length == 0)
        {
            w.NameError = "Name cannot be blank.";
            w.NameInput.SetValue(w.Instance.Name);
            return;
        }

        if (newName.Equals(w.Instance.Name, StringComparison.Ordinal))
        {
            w.NameError = null;
            return;
        }

        if (!w.Instance.TryRename(newName))
        {
            w.NameError = $"A terminal named '{newName}' already exists.";
            w.NameInput.SetValue(w.Instance.Name);
            return;
        }

        w.NameError = null;
    }

    private void CreateFromDraft(string name)
    {
        // Attach an optional startup command to the chosen shell (or the default shell when
        // none was picked). Clone so the per-frame shell-list instance is never mutated.
        var launch = _draftShell?.Options;
        string startupCommand = _startupCommandInput.ToString().Trim();
        if (!string.IsNullOrEmpty(startupCommand))
        {
            launch = (launch ?? ProcessLaunchOptions.CreateDefault()).Clone();
            launch.StartupCommand = startupCommand;
        }

        var record = new InWorldTerminalRecord
        {
            Name = name,
            Cols = Math.Clamp(_draftCols, 8, 400),
            Rows = Math.Clamp(_draftRows, 4, 200),
            Mode = _draftMode,
            TargetVehicleId = _draftVehicleId,
            TargetPartId = _draftPartId,
            TargetPartIndex = _draftPartIndex,
            TargetSubPartId = _draftSubPartId,
            Launch = launch,
            ThemeName = _draftThemeName,
        };

        // Anchored to a purrTTY screen (a Flat Terminal part): fill it, and keep filling it.
        if (_draftMode == InWorldTerminalRecord.ModePart)
        {
            Part? screen = VehicleLookup.FindSubPart(
                VehicleLookup.FindPart(VehicleLookup.Resolve(_draftVehicleId), _draftPartId, _draftPartIndex), _draftSubPartId);
            if (TerminalScreen.IsScreen(screen))
            {
                TerminalScreen.Fit(record, screen!);
                record.FitScreen = true;
            }
        }

        if (_manager.Create(record) is null)
        {
            _createError = "Failed to create (see log).";
            return;
        }

        if (startupCommand.Length > 0)
        {
            _startupHistory.Record(startupCommand);
        }

        _nameInput.Clear();
        _startupCommandInput.Clear();
        _draftShell = null;
        _draftThemeName = null;
        _draftVehicleId = "";
        _draftPartId = "";
        _draftPartIndex = 0;
        _draftSubPartId = "";
        _createError = null;
    }

    private void DrawPartForm(InWorldTerminalRecord s, ConsoleDialog dialog)
    {
        Part? screen = VehicleLookup.FindSubPart(
            VehicleLookup.FindPart(VehicleLookup.Resolve(s.TargetVehicleId), s.TargetPartId, s.TargetPartIndex), s.TargetSubPartId);
        bool fitted = s.FitScreen && TerminalScreen.IsScreen(screen);

        ConsoleUi.Section("Anchor", first: true);
        DrawVehiclePartPicker(s.TargetVehicleId, s.TargetPartId, s.TargetPartIndex, s.TargetSubPartId,
            v => s.TargetVehicleId = v, (p, i) => (s.TargetPartId, s.TargetPartIndex) = (p, i),
            sp => s.TargetSubPartId = sp,
            onScreen: picked =>
            {
                TerminalScreen.Fit(s, picked);
                s.FitScreen = true;
            });

        // On a purrTTY screen: fill it (following the part's scale) or place the panel freely.
        if (TerminalScreen.IsScreen(screen))
        {
            bool fit = s.FitScreen;
            if (ConsoleUi.CheckboxRow("Fill the Screen", "iw-fit-screen", ref fit,
                    "Covers the screen part exactly and follows its scale. Off: place the panel yourself."))
            {
                s.FitScreen = fit;
                if (fit)
                {
                    TerminalScreen.Fit(s, screen!);
                }

                dialog.Refit();
            }

            dialog.TrackLast("FitScreen");
        }

        ConsoleUi.Section("Placement");

        // Fitted to a screen, the placement just mirrors it (re-seated every frame).
        if (fitted)
        {
            ImGui.BeginDisabled();
        }

        MetresRow("Offset X", "iw-px", s.PartOffsetX, -200f, 200f, v => s.PartOffsetX = v);
        MetresRow("Offset Y", "iw-py", s.PartOffsetY, -200f, 200f, v => s.PartOffsetY = v);
        MetresRow("Offset Z", "iw-pz", s.PartOffsetZ, -200f, 200f, v => s.PartOffsetZ = v);
        DegreesRow("Pitch", "iw-prx", s.PartRotationX, v => s.PartRotationX = v);
        DegreesRow("Yaw", "iw-pry", s.PartRotationY, v => s.PartRotationY = v);
        DegreesRow("Roll", "iw-prz", s.PartRotationZ, v => s.PartRotationZ = v);
        MetresRow("Width", "iw-pw", s.PartWidthMeters, 0.05f, 100f, v => s.PartWidthMeters = v, 0.02f);
        MetresRow("Height", "iw-ph", s.PartHeightMeters, 0.05f, 100f, v => s.PartHeightMeters = v, 0.02f);

        if (fitted)
        {
            ImGui.EndDisabled();
            ConsoleUi.Gap();
            ConsoleUi.Hint("Follows the screen part. Turn off Fill the Screen to place it yourself.");
        }
    }

    private static void DrawBillboardForm(InWorldTerminalRecord s, ConsoleDialog dialog)
    {
        ConsoleUi.Section("Placement", first: true);
        MetresRow("Distance", "iw-bd", s.BillboardDistance, 0.2f, 200f, v => s.BillboardDistance = v);
        MetresRow("Offset X", "iw-bx", s.BillboardOffsetX, -100f, 100f, v => s.BillboardOffsetX = v, 0.02f);
        MetresRow("Offset Y", "iw-by", s.BillboardOffsetY, -100f, 100f, v => s.BillboardOffsetY = v, 0.02f);
        MetresRow("Width", "iw-bw", s.BillboardWidthMeters, 0.05f, 100f, v => s.BillboardWidthMeters = v, 0.02f);
        MetresRow("Height", "iw-bh", s.BillboardHeightMeters, 0.05f, 100f, v => s.BillboardHeightMeters = v, 0.02f);
        DegreesRow("Pitch", "iw-brx", s.BillboardRotationX, v => s.BillboardRotationX = v);
        DegreesRow("Yaw", "iw-bry", s.BillboardRotationY, v => s.BillboardRotationY = v);
        DegreesRow("Roll", "iw-brz", s.BillboardRotationZ, v => s.BillboardRotationZ = v);

        ConsoleUi.Section("Behaviour");
        bool alwaysOnTop = s.BillboardAlwaysOnTop;
        if (ConsoleUi.CheckboxRow("Always on Top", "iw-bb-top", ref alwaysOnTop, "Drawn over the world, ignoring depth."))
        {
            s.BillboardAlwaysOnTop = alwaysOnTop;
        }

        dialog.TrackLast("AlwaysOnTop");

        // Opt a billboard into ego-space click-to-focus (it is menu-only by default).
        bool clickToFocus = s.BillboardClickToFocus;
        if (ConsoleUi.CheckboxRow("Click to Focus", "iw-bb-click", ref clickToFocus, "A click on the panel focuses it."))
        {
            s.BillboardClickToFocus = clickToFocus;
        }
    }

    // Tiered Vehicle → Part → Sub-part selection (all filtered combo rows). Changing the vehicle resets part + sub-part;
    // changing the part resets the sub-part. The Part combo lists only top-level parts;
    // selecting a part is enough to anchor to it, and its sub-parts populate the
    // separate Sub-part combo — picking "(none)" there de-selects (anchors to the part).
    // Empty vehicle id = the controlled vehicle (the anchor follows the player); empty
    // part id = that vehicle's first part. Copies of one part share its id, so a part is
    // id + index (VehicleLookup.FindPart). Picking a part that carries a purrTTY screen
    // (TerminalScreen) selects that screen sub-part, and picking a screen calls onScreen
    // (the configure form fits the panel to it; the create form fits on create).
    private void DrawVehiclePartPicker(
        string vehicleId, string partId, int partIndex, string subPartId,
        Action<string> setVehicle, Action<string, int> setPart, Action<string> setSubPart,
        Action<Part>? onScreen)
    {
        var vehicles = VehicleLookup.GetAll();

        var vItems = new List<(string Key, string Label)> { ("", "(controlled vehicle)") };
        foreach (var v in vehicles)
        {
            vItems.Add((v.Id, v.Id));
        }

        string vPreview = string.IsNullOrEmpty(vehicleId) ? "(controlled vehicle)" : vehicleId;
        if (ConsoleForms.FilterComboRow("Vehicle", "iw-vehicle", vPreview, _vehicleFilter, vItems, out string? pickedV,
                "The controlled vehicle follows whichever craft you fly.") && pickedV != null)
        {
            setVehicle(pickedV);
            setPart(string.Empty, 0);
            setSubPart(string.Empty);
        }

        var resolved = VehicleLookup.Resolve(vehicleId);

        // Part: top-level parts only (sub-parts go in their own combo below). Key "index:id".
        var pItems = new List<(string Key, string Label)> { ("", "(auto: first part)") };
        if (resolved != null)
        {
            foreach (Part p in resolved.Parts.Parts)
            {
                int index = VehicleLookup.IndexOf(resolved, p);
                pItems.Add(($"{index}:{p.Id}", PartLabel(p, index)));
            }
        }

        string pPreview = string.IsNullOrEmpty(partId) ? "(auto: first part)" : PartIdLabel(partId, partIndex);
        if (ConsoleForms.FilterComboRow("Part", "iw-part", pPreview, _partFilter, pItems, out string? pickedP) && pickedP != null)
        {
            int colon = pickedP.IndexOf(':');
            int pickedIndex = colon > 0 && int.TryParse(pickedP.AsSpan(0, colon), out int n) ? n : 0;
            string pickedId = colon > 0 ? pickedP[(colon + 1)..] : pickedP;
            setPart(pickedId, pickedIndex);
            Part? pickedPart = VehicleLookup.FindPart(resolved, pickedId, pickedIndex);
            Part? pickedScreen = TerminalScreen.Find(pickedPart);
            if (pickedScreen != null && !ReferenceEquals(pickedScreen, pickedPart))
            {
                setSubPart(pickedScreen.Id);
                onScreen?.Invoke(pickedScreen);
            }
            else
            {
                setSubPart(string.Empty);
            }
        }

        // Sub-part: children of the selected top-level part. "(none)" de-selects
        // (anchors to the part itself); disabled until a specific part is picked.
        Part? selectedPart = VehicleLookup.FindPart(resolved, partId, partIndex);
        var spItems = new List<(string Key, string Label)> { ("", "(none: the part itself)") };
        if (selectedPart != null)
        {
            foreach (Part sub in selectedPart.SubParts)
            {
                spItems.Add((sub.Id, PartLabel(sub)));
            }
        }

        bool noPart = selectedPart == null;
        if (noPart)
        {
            ImGui.BeginDisabled();
        }

        string spPreview = string.IsNullOrEmpty(subPartId) ? "(none: the part itself)" : subPartId;
        if (ConsoleForms.FilterComboRow("Sub-Part", "iw-subpart", spPreview, _subPartFilter, spItems, out string? pickedSP) && pickedSP != null)
        {
            setSubPart(pickedSP);
            Part? pickedSub = VehicleLookup.FindSubPart(selectedPart, pickedSP);
            if (TerminalScreen.IsScreen(pickedSub))
            {
                onScreen?.Invoke(pickedSub!);
            }
        }

        if (noPart)
        {
            ImGui.EndDisabled();
        }
    }

    // The free-typed startup-command box (its own labeled row) plus, on the row below under
    // a blank label cell, a full-width "History" filter-combo that recalls previously used
    // values (purrTTY.Display.Configuration.StartupCommandHistory, loaded once and cached —
    // no per-frame file IO). Picking an entry fills the input; the value itself is recorded
    // to history only on a successful create (CreateFromDraft).
    private void DrawStartupCommandInput(ImInputString input, ImInputString historyFilter, string id)
    {
        ConsoleUi.TextRow("Startup Command", id, input, "Typed into the shell once it starts.");

        var history = _startupHistory.Entries;
        bool hasHistory = history.Count > 0;
        if (!hasHistory)
        {
            ImGui.BeginDisabled();
        }

        var items = new List<(string Key, string Label)>(history.Count);
        foreach (string cmd in history)
        {
            items.Add((cmd, cmd));
        }

        if (ConsoleForms.FilterComboRow("Recent", id + "-history", hasHistory ? "Pick a recent command..." : "None yet",
                historyFilter, items, out string? picked) && picked != null)
        {
            input.SetValue(picked);
        }

        if (!hasHistory)
        {
            ImGui.EndDisabled();
        }
    }

    // Returns true (with the picked name) when a theme is chosen this frame. Draws a
    // filtered combo over the catalog; an empty preview means "(default)".
    private bool DrawThemePicker(string id, ref string? selected, ImInputString filter)
    {
        var items = new List<(string Key, string Label)>();
        if (_manager.Catalog is { } catalog)
        {
            foreach (var theme in catalog.UserThemes)
            {
                items.Add((theme.Name, $"{theme.Name}  (saved)"));
            }

            foreach (var theme in catalog.BuiltInThemes)
            {
                items.Add((theme.Name, theme.Name));
            }
        }

        if (ConsoleForms.FilterComboRow("Theme", id, selected ?? "(default)", filter, items, out string? picked) && picked != null)
        {
            selected = picked;
            return true;
        }

        return false;
    }

    private List<(string Label, ProcessLaunchOptions Options)> BuildShellList()
    {
        var list = new List<(string, ProcessLaunchOptions)>
        {
            ("Default Shell", ProcessLaunchOptions.CreateDefault()),
        };

        var config = _manager.Config;
        var snapshot = ShellMenuCache.Current;
        if (snapshot != null)
        {
            foreach (var (label, type) in snapshot.Entries)
            {
                switch (type)
                {
                    case ShellType.Wsl:
                        foreach (var d in snapshot.WslDistributions)
                        {
                            list.Add(($"WSL: {d.DisplayName}", ProcessLaunchOptions.CreateWsl(d.Name)));
                        }

                        break;
                    case ShellType.Auto:
                        foreach (var u in snapshot.UnixShells)
                        {
                            list.Add((u.DisplayName, ProcessLaunchOptions.CreateCustom(u.Path)));
                        }

                        break;
                    case ShellType.PowerShell:
                        list.Add((label, ProcessLaunchOptions.CreatePowerShell()));
                        break;
                    case ShellType.PowerShellCore:
                        list.Add((label, ProcessLaunchOptions.CreatePowerShellCore()));
                        break;
                    case ShellType.Cmd:
                        list.Add((label, ProcessLaunchOptions.CreateCmd()));
                        break;
                    case ShellType.CustomGame:
                        if (config != null)
                        {
                            list.Add((label, config.CreateGameShellLaunchOptions()));
                        }

                        break;
                }
            }
        }
        else if (config != null)
        {
            list.Add(("Game Console", config.CreateGameShellLaunchOptions()));
        }

        foreach (var (id, metadata) in CustomShellRegistry.Instance.GetAvailableShells())
        {
            if (id == nameof(GameConsoleShell))
            {
                continue;
            }

            list.Add((metadata.Name, ProcessLaunchOptions.CreateCustomGame(id)));
        }

        return list;
    }

    private bool InstanceIsLive(InWorldTerminalInstance instance)
    {
        var instances = _manager.Instances;
        for (int i = 0; i < instances.Count; i++)
        {
            if (ReferenceEquals(instances[i], instance))
            {
                return true;
            }
        }

        return false;
    }

    private static string PartLabel(Part p)
        => string.IsNullOrEmpty(p.DisplayName) ? p.Id : $"{p.DisplayName} ({p.Id})";

    // A top-level part's label; copies after the first get " #2", " #3", ...
    private static string PartLabel(Part p, int index)
        => index == 0 ? PartLabel(p) : $"{PartLabel(p)} #{index + 1}";

    private static string PartIdLabel(string partId, int index)
        => index == 0 ? partId : $"{partId} #{index + 1}";

    // A length in metres in a console well, 0.05 m a pixel unless given.
    private static void MetresRow(string label, string id, float value, float min, float max, Action<float> set,
        float speed = 0.05f)
    {
        float v = value;
        if (ConsoleUi.DragFloatRow(label, id, ref v, min, max, speed, "%.2f",
                v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m"))
        {
            set(v);
        }
    }

    // An angle in degrees, -180 to 180, half a degree a pixel.
    private static void DegreesRow(string label, string id, float value, Action<float> set)
    {
        float v = value;
        if (ConsoleUi.DragFloatRow(label, id, ref v, -180f, 180f, 0.5f, "%.1f",
                v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " deg"))
        {
            set(v);
        }
    }

    // One open configure window: its target instance, a stable id (for the window's
    // identity + position cascade), its console shell, and the per-window edit buffers (name + draft grid
    // size). Re-pointed at the rebuilt instance after an "Apply size" recreate.
    private sealed class ConfigWindow
    {
        public ConfigWindow(InWorldTerminalInstance instance, int id)
        {
            Instance = instance;
            Id = id;
            // Cascade new windows so several configure windows don't stack exactly.
            float cascade = (id % 6) * 0.015f;
            Dialog = new ConsoleDialog("config" + id, "purrTTY.InWorld.Configure." + id, "CONFIGURE", "MSC-PCF",
                28f, 30f, 0.10f + cascade, 0.14f + cascade);
            Dialog.Open();
            NameInput.SetValue(instance.Name);
            ResizeCols = instance.Record.Cols;
            ResizeRows = instance.Record.Rows;
        }

        public InWorldTerminalInstance Instance { get; private set; }
        public int Id { get; }
        public ConsoleDialog Dialog { get; }
        public ImInputString NameInput { get; } = new(64);

        // Fields (not properties): passed by ref to ImGui widgets.
        public int ResizeCols;
        public int ResizeRows;
        public string? NameError;

        // Re-target this window at the rebuilt instance after a grid-size recreate.
        public void Rebind(InWorldTerminalInstance instance)
        {
            Instance = instance;
            ResizeCols = instance.Record.Cols;
            ResizeRows = instance.Record.Rows;
            NameInput.SetValue(instance.Name);
            NameError = null;
        }
    }
}
