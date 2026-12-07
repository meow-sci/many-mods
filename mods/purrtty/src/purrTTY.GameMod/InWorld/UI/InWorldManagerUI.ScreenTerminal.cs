using Brutal.ImGuiApi;
using KSA;
using purrTTY.Core.Terminal;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Rendering;
using purrTTY.GameMod.InWorld.Settings;
using purrTTY.GameMod.UI;
using float2 = Brutal.Numerics.float2;

namespace purrTTY.GameMod.InWorld.UI;

/// <summary>
///     The "Create In-Game Terminal" window: puts a terminal on one of purrTTY's screen parts
///     (the Flat Terminal) in a few picks. Choose the craft, one of its screens, the kind of
///     terminal (any shell or game shell the New Tab menu offers, plus an optional startup
///     command), the theme and the grid size. The terminal fills the screen exactly and keeps
///     filling it as the part is scaled (<see cref="InWorldTerminalRecord.FitScreen"/>); its top
///     is the edge with the red marker, however the part is mounted. By default the rows follow
///     the columns so the grid has the screen's proportions and no bars.
/// </summary>
public sealed partial class InWorldManagerUI
{
    private const string ScreenWindowId = "Create In-Game Terminal##purrtty_screen_terminal";
    private const string ScreenBaseName = "Screen";

    private static readonly string[] ScreenLabels =
    {
        "Name", "Craft", "Screen", "Source", "View tag", "Terminal", "Startup command", "Theme", "Columns", "Rows",
    };

    private readonly ImInputString _screenNameInput = new(64);
    private readonly ImInputString _screenStartupInput = new(512);
    private readonly ImInputString _screenStartupFilter = new(64);
    private readonly ImInputString _screenShellFilter = new(64);
    private readonly ImInputString _screenThemeFilter = new(64);
    private readonly ImInputString _screenCraftFilter = new(64);
    private readonly ImInputString _screenPartFilter = new(64);

    private bool _screenVisible;
    private bool _screenRequestFocus;
    private string? _screenVehicleId;
    private string? _screenPartId;
    private int _screenPartIndex;
    private (string Label, ProcessLaunchOptions Options)? _screenShell;
    private string? _screenThemeName;
    private int _screenCols = 80;
    private int _screenRows = 32;
    private bool _screenRowsFollow = true;

    // Source: 0 = the panel's own shell, n = a view of in-game PTY[n] (purr pty), with its view tag.
    private int _screenPtyId;
    private int _screenViewTag = 1;
    private string? _screenError;

    /// <summary>Shows (and brings to front) the Create In-Game Terminal window (from the menu).</summary>
    public void RequestOpenScreenTerminal()
    {
        _screenVisible = true;
        _screenRequestFocus = true;
        _screenError = null;
        if (_screenNameInput.ToString().Trim().Length == 0)
        {
            _screenNameInput.SetValue(TerminalTargetRegistry.SuggestUniqueName(ScreenBaseName));
        }

        // Start on the controlled craft's first free screen; keep an earlier pick that still exists.
        if (ScreenSelection() == null)
        {
            _screenVehicleId = null;
            _screenPartId = null;
        }
    }

    private void DrawScreenTerminalWindow()
    {
        if (!_screenVisible)
        {
            return;
        }

        if (_screenRequestFocus)
        {
            _screenRequestFocus = false;
            ImGui.SetNextWindowFocus();
        }

        ImGui.SetNextWindowSize(new float2(520f, 0f), ImGuiCond.FirstUseEver);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(16f, 16f));
        bool visible = ImGui.Begin(ScreenWindowId, ref _screenVisible, ImGuiWindowFlags.AlwaysAutoResize);
        ImGui.PopStyleVar();
        if (!visible)
        {
            ImGui.End();
            return;
        }

        DrawScreenTerminalForm();
        ImGui.End();
    }

    private void DrawScreenTerminalForm()
    {
        // Crafts that carry at least one purrTTY screen; the controlled craft first.
        var crafts = new List<(Vehicle Vehicle, List<TerminalScreen.Placement> Screens)>();
        var controlled = Program.ControlledVehicle;
        foreach (var vehicle in VehicleLookup.GetAll())
        {
            var screens = TerminalScreen.FindAll(vehicle);
            if (screens.Count > 0)
            {
                crafts.Insert(ReferenceEquals(vehicle, controlled) ? 0 : crafts.Count, (vehicle, screens));
            }
        }

        if (crafts.Count == 0)
        {
            ImGui.TextWrapped("No craft has a screen part yet. Add a Flat Terminal (Landscape or Portrait) "
                + "to a craft in the vehicle editor, then come back here.");
            return;
        }

        // Resolve the current pick, defaulting to the first craft's first free screen.
        int craftIndex = crafts.FindIndex(c => c.Vehicle.Id == _screenVehicleId);
        if (craftIndex < 0)
        {
            craftIndex = 0;
            _screenVehicleId = crafts[0].Vehicle.Id;
            _screenPartId = null;
        }

        var craft = crafts[craftIndex];
        int screenIndex = craft.Screens.FindIndex(p => p.Part.Id == _screenPartId && p.PartIndex == _screenPartIndex);
        if (screenIndex < 0)
        {
            screenIndex = Math.Max(0, craft.Screens.FindIndex(p => ScreenUser(craft.Vehicle, p) == null));
            SelectScreen(craft.Screens[screenIndex]);
        }

        var placement = craft.Screens[screenIndex];
        var screenSize = placement.Screen.ScaleTotal;
        float screenWidth = (float)screenSize.X;
        float screenHeight = (float)screenSize.Y;

        var shells = BuildShellList();
        float labelWidth = ImGuiWidgets.MeasureLabelWidth(ScreenLabels);
        if (ImGuiWidgets.BeginFormTableFixed("##st_form", labelWidth))
        {
            ImGuiWidgets.FormRow("Name");
            ImGui.InputText("##st_name", _screenNameInput, ImGuiInputTextFlags.None);
            _screenNameInput.EvaluateLength();

            ImGuiWidgets.FormRow("Craft");
            var craftItems = new List<(string Key, string Label)>(crafts.Count);
            foreach (var (vehicle, screens) in crafts)
            {
                craftItems.Add((vehicle.Id, CraftLabel(vehicle, screens.Count, controlled)));
            }

            if (ImGuiWidgets.FilterCombo("##st_craft", CraftLabel(craft.Vehicle, craft.Screens.Count, controlled),
                    _screenCraftFilter, craftItems, out string? pickedCraft) && pickedCraft != null)
            {
                _screenVehicleId = pickedCraft;
                _screenPartId = null; // the next frame picks that craft's first free screen
            }

            ImGuiWidgets.FormRow("Screen");
            var screenItems = new List<(string Key, string Label)>(craft.Screens.Count);
            for (int i = 0; i < craft.Screens.Count; i++)
            {
                screenItems.Add((i.ToString(), ScreenLabel(craft.Vehicle, craft.Screens[i], i)));
            }

            if (ImGuiWidgets.FilterCombo("##st_screen", ScreenLabel(craft.Vehicle, placement, screenIndex),
                    _screenPartFilter, screenItems, out string? pickedScreen)
                && int.TryParse(pickedScreen, out int pickedIndex) && pickedIndex >= 0 && pickedIndex < craft.Screens.Count)
            {
                SelectScreen(craft.Screens[pickedIndex]);
            }

            ImGuiWidgets.FormRow("Source");
            DrawPtySource();
            bool ptySource = _screenPtyId > 0;
            if (ptySource)
            {
                ImGuiWidgets.FormRow("View tag");
                ImGui.DragInt("##st_view_tag", ref _screenViewTag, 0.1f, 0, 999, "%d");
                _screenViewTag = Math.Clamp(_screenViewTag, 0, 999);
                // The PTY decides the program, the size and (shared by every view) the colours.
                ImGui.BeginDisabled();
            }

            ImGuiWidgets.FormRow("Terminal");
            var shellItems = new List<(string Key, string Label)>(shells.Count);
            for (int i = 0; i < shells.Count; i++)
            {
                shellItems.Add((i.ToString(), shells[i].Label));
            }

            if (ImGuiWidgets.FilterCombo("##st_shell", _screenShell?.Label ?? "Default Shell", _screenShellFilter, shellItems, out string? shellKey)
                && int.TryParse(shellKey, out int shellIdx) && shellIdx >= 0 && shellIdx < shells.Count)
            {
                _screenShell = shells[shellIdx];
            }

            DrawStartupCommandInput(_screenStartupInput, _screenStartupFilter, "##st_startup");

            ImGuiWidgets.FormRow("Theme");
            DrawThemePicker("##st_theme", ref _screenThemeName, _screenThemeFilter);

            ImGuiWidgets.FormRow("Columns");
            ImGui.DragInt("##st_cols", ref _screenCols, 0.5f, 8, 400, "%d");
            _screenCols = Math.Clamp(_screenCols, 8, 400);

            ImGuiWidgets.FormRow("Rows");
            if (_screenRowsFollow)
            {
                _screenRows = MatchingRows(_screenCols, screenWidth, screenHeight);
                ImGui.BeginDisabled();
            }

            ImGui.DragInt("##st_rows", ref _screenRows, 0.5f, 4, 200, "%d");
            _screenRows = Math.Clamp(_screenRows, 4, 200);
            if (_screenRowsFollow)
            {
                ImGui.EndDisabled();
            }

            ImGuiWidgets.FormRow(string.Empty);
            ImGui.Checkbox("Rows follow the screen's shape##st_rows_follow", ref _screenRowsFollow);
            if (ptySource)
            {
                ImGui.EndDisabled();
            }

            ImGuiWidgets.EndFormTable();
        }

        ImGui.Spacing();
        ImGui.TextDisabled($"Fills the {screenWidth:0.###} x {screenHeight:0.###} m screen; its top is the red marker.");
        if (ScreenUser(craft.Vehicle, placement) is { } user)
        {
            ImGui.TextColored(ImGuiWidgets.WarningColor, $"'{user}' already shows on this screen; the new terminal will cover it.");
        }

        string name = _screenNameInput.ToString().Trim();
        bool nameFree = name.Length > 0 && TerminalTargetRegistry.IsNameAvailable(name);

        ImGui.Spacing();
        if (!nameFree)
        {
            ImGui.BeginDisabled();
        }

        if (ImGui.Button(" Create terminal ##st_create", new float2(-1f, 0f)) && nameFree)
        {
            CreateOnScreen(name, craft.Vehicle, placement);
        }

        if (!nameFree)
        {
            ImGui.EndDisabled();
        }

        if (name.Length > 0 && !TerminalTargetRegistry.IsNameAvailable(name))
        {
            ImGui.TextColored(ImGuiWidgets.WarningColor, $"A terminal named '{name}' already exists.");
        }

        if (!string.IsNullOrEmpty(_screenError))
        {
            ImGui.TextColored(ImGuiWidgets.ErrorColor, _screenError);
        }
    }

    // "Own shell" or one of the existing PTYs; a PTY that was removed falls back to the shell.
    private void DrawPtySource()
    {
        var ptys = purrTTY.Pty.PtyRegistry.Shared.All;
        if (_screenPtyId > 0 && purrTTY.Pty.PtyRegistry.Shared.Find(_screenPtyId) is null)
        {
            _screenPtyId = 0;
        }

        string preview = _screenPtyId == 0 ? "Own shell" : $"PTY[{_screenPtyId}]";
        if (!ImGui.BeginCombo("##st_source", preview))
        {
            return;
        }

        try
        {
            if (ImGui.Selectable("Own shell", _screenPtyId == 0))
            {
                _screenPtyId = 0;
            }

            foreach (var pty in ptys)
            {
                if (ImGui.Selectable($"PTY[{pty.Id}] {pty.Cols}x{pty.Rows} ({pty.Views} views)##st_pty_{pty.Id}", _screenPtyId == pty.Id))
                {
                    _screenPtyId = pty.Id;
                    _screenViewTag = pty.Views + 1;
                }
            }

            if (ptys.Count == 0)
            {
                ImGui.TextDisabled("No PTYs: create one with purr pty new 1");
            }
        }
        finally
        {
            ImGui.EndCombo();
        }
    }

    private void CreateOnScreen(string name, Vehicle vehicle, TerminalScreen.Placement placement)
    {
        // Clone so the per-frame shell-list instance is never mutated.
        var launch = _screenShell?.Options;
        string startupCommand = _screenStartupInput.ToString().Trim();
        if (startupCommand.Length > 0)
        {
            launch = (launch ?? ProcessLaunchOptions.CreateDefault()).Clone();
            launch.StartupCommand = startupCommand;
        }

        var record = new InWorldTerminalRecord
        {
            Name = name,
            Cols = _screenCols,
            Rows = _screenRows,
            Mode = InWorldTerminalRecord.ModePart,
            TargetVehicleId = vehicle.Id,
            TargetPartId = placement.Part.Id,
            TargetPartIndex = placement.PartIndex,
            Launch = launch,
            ThemeName = _screenThemeName,
            FitScreen = true,
            PtyId = _screenPtyId,
            ViewTag = _screenViewTag,
        };
        TerminalScreen.Fit(record, placement.Screen);

        if (_manager.Create(record) is null)
        {
            _screenError = "Failed to create (see log).";
            return;
        }

        if (startupCommand.Length > 0)
        {
            _startupHistory.Record(startupCommand);
        }

        // Ready for the next one: a fresh name, the next free screen.
        _screenNameInput.SetValue(TerminalTargetRegistry.SuggestUniqueName(ScreenBaseName));
        _screenPartId = null;
        _screenError = null;
        _screenVisible = false;
    }

    // The selected craft + screen while both still exist, else null.
    private TerminalScreen.Placement? ScreenSelection()
    {
        if (string.IsNullOrEmpty(_screenVehicleId) || string.IsNullOrEmpty(_screenPartId))
        {
            return null;
        }

        var vehicle = VehicleLookup.GetAll().Find(v => v.Id == _screenVehicleId);
        foreach (var p in TerminalScreen.FindAll(vehicle))
        {
            if (p.Part.Id == _screenPartId && p.PartIndex == _screenPartIndex)
            {
                return p;
            }
        }

        return null;
    }

    private void SelectScreen(TerminalScreen.Placement placement)
    {
        _screenPartId = placement.Part.Id;
        _screenPartIndex = placement.PartIndex;
    }

    // The rows that give a cols-wide grid the screen's proportions with this window's theme font.
    private int MatchingRows(int cols, float screenWidth, float screenHeight)
    {
        if (_manager.Config is not { } config || _manager.Catalog is not { } catalog)
        {
            return _screenRows;
        }

        var (cellWidth, cellHeight) = InWorldTerminalRenderer.CellSizeFor(config, catalog, _screenThemeName);
        return Math.Clamp(PanelFit.RowsToFill(cols, cellWidth, cellHeight, screenWidth, screenHeight), 4, 200);
    }

    // The name of a live terminal already anchored to this screen, or null.
    private string? ScreenUser(Vehicle vehicle, TerminalScreen.Placement placement)
    {
        foreach (var instance in _manager.Instances)
        {
            var r = instance.Record;
            if (!r.IsBillboard && r.TargetVehicleId == vehicle.Id && r.TargetPartId == placement.Part.Id
                && r.TargetPartIndex == placement.PartIndex && r.TargetSubPartId == placement.Screen.Id)
            {
                return instance.Name;
            }
        }

        return null;
    }

    private static string CraftLabel(Vehicle vehicle, int screens, Vehicle? controlled)
    {
        string suffix = screens == 1 ? "1 screen" : $"{screens} screens";
        return ReferenceEquals(vehicle, controlled) ? $"{vehicle.Id} (controlled, {suffix})" : $"{vehicle.Id} ({suffix})";
    }

    private string ScreenLabel(Vehicle vehicle, TerminalScreen.Placement placement, int index)
    {
        var size = placement.Screen.ScaleTotal;
        string label = $"{index + 1}. {placement.Part.DisplayName}  {size.X:0.###} x {size.Y:0.###} m";
        return ScreenUser(vehicle, placement) is { } user ? $"{label}  (shows '{user}')" : label;
    }
}
