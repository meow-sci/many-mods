using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;
using purrTTY.Core.Terminal;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Rendering;
using purrTTY.GameMod.InWorld.Settings;
using purrTTY.GameMod.UI;

namespace purrTTY.GameMod.InWorld.UI;

/// <summary>
///     The "Create In-Game Terminal" window in the game's console style (MSC-PSC): puts a terminal on one of purrTTY's screen parts
///     (the Flat Terminal) in a few picks. Choose the craft, one of its screens, the kind of
///     terminal (any shell or game shell the New Tab menu offers, plus an optional startup
///     command), the theme and the grid size. The terminal fills the screen exactly and keeps
///     filling it as the part is scaled (<see cref="InWorldTerminalRecord.FitScreen"/>); its top
///     is the edge with the red marker, however the part is mounted. By default the rows follow
///     the columns so the grid has the screen's proportions and no bars.
/// </summary>
public sealed partial class InWorldManagerUI
{
    private const string ScreenBaseName = "Screen";

    private readonly ConsoleDialog _screenDialog =
        new("screen", "purrTTY.ScreenTerminal", "NEW SCREEN TERMINAL", "MSC-PSC", 30f, 34f, 0.42f, 0.14f);

    private readonly ImInputString _screenNameInput = new(64);
    private readonly ImInputString _screenStartupInput = new(512);
    private readonly ImInputString _screenStartupFilter = new(64);
    private readonly ImInputString _screenShellFilter = new(64);
    private readonly ImInputString _screenThemeFilter = new(64);
    private readonly ImInputString _screenCraftFilter = new(64);
    private readonly ImInputString _screenPartFilter = new(64);

    private string? _screenVehicleId;
    private string? _screenPartId;
    private int _screenPartIndex;
    private (string Label, ProcessLaunchOptions Options)? _screenShell;
    private string? _screenThemeName;
    private int _screenCols = 80;
    private int _screenRows = 32;
    private bool _screenRowsFollow = true;
    private string? _screenError;

    /// <summary>Shows (and brings to front) the Create In-Game Terminal window (from the menu).</summary>
    public void RequestOpenScreenTerminal()
    {
        _screenDialog.Open();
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

    /// <summary>The Create In-Game Terminal window's shell (for <c>purrtty.dialogs</c>).</summary>
    internal ConsoleDialog ScreenDialog => _screenDialog;

    private void DrawScreenTerminalWindow()
    {
        if (!_screenDialog.Begin())
        {
            return;
        }

        string? warning = null;
        try
        {
            warning = DrawScreenTerminalForm();
        }
        finally
        {
            _screenDialog.EndBody();
        }

        _screenDialog.Footer(warning ?? "The terminal's top is the red marker", warning != null);
        _screenDialog.End();
    }

    // Returns a warning for the footer, or null.
    private string? DrawScreenTerminalForm()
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
            ConsoleUi.Section("No Screens", first: true);
            ConsoleUi.Hint("No craft has a screen part yet. Add a Flat Terminal (Landscape or Portrait) to a craft in "
                + "the vehicle editor, then come back here.");
            return null;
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

        ConsoleUi.Section("Where", first: true);
        var craftItems = new List<(string Key, string Label)>(crafts.Count);
        foreach (var (vehicle, screens) in crafts)
        {
            craftItems.Add((vehicle.Id, CraftLabel(vehicle, screens.Count, controlled)));
        }

        if (ConsoleForms.FilterComboRow("Craft", "st-craft", CraftLabel(craft.Vehicle, craft.Screens.Count, controlled),
                _screenCraftFilter, craftItems, out string? pickedCraft) && pickedCraft != null)
        {
            _screenVehicleId = pickedCraft;
            _screenPartId = null; // the next frame picks that craft's first free screen
        }

        _screenDialog.Track("Craft", ConsoleForms.LastControl.Min, ConsoleForms.LastControl.Max);
        var screenItems = new List<(string Key, string Label)>(craft.Screens.Count);
        for (int i = 0; i < craft.Screens.Count; i++)
        {
            screenItems.Add((i.ToString(), ScreenLabel(craft.Vehicle, craft.Screens[i], i)));
        }

        if (ConsoleForms.FilterComboRow("Screen", "st-screen", ScreenLabel(craft.Vehicle, placement, screenIndex),
                _screenPartFilter, screenItems, out string? pickedScreen)
            && int.TryParse(pickedScreen, out int pickedIndex) && pickedIndex >= 0 && pickedIndex < craft.Screens.Count)
        {
            SelectScreen(craft.Screens[pickedIndex]);
        }

        _screenDialog.Track("Screen", ConsoleForms.LastControl.Min, ConsoleForms.LastControl.Max);
        ConsoleUi.Readout("Screen Size", $"{screenWidth:0.###} x {screenHeight:0.###} m");

        ConsoleUi.Section("Terminal");
        ConsoleUi.TextRow("Name", "st-name", _screenNameInput);
        _screenDialog.TrackLast("Name");
        var shells = BuildShellList();
        var shellItems = new List<(string Key, string Label)>(shells.Count);
        for (int i = 0; i < shells.Count; i++)
        {
            shellItems.Add((i.ToString(), shells[i].Label));
        }

        if (ConsoleForms.FilterComboRow("Shell", "st-shell", _screenShell?.Label ?? "Default Shell", _screenShellFilter,
                shellItems, out string? shellKey)
            && int.TryParse(shellKey, out int shellIdx) && shellIdx >= 0 && shellIdx < shells.Count)
        {
            _screenShell = shells[shellIdx];
        }

        DrawStartupCommandInput(_screenStartupInput, _screenStartupFilter, "st-startup");
        DrawThemePicker("st-theme", ref _screenThemeName, _screenThemeFilter);

        ConsoleUi.Section("Grid");
        ConsoleUi.DragIntRow("Columns", "st-cols", ref _screenCols, 8, 400, 0.5f);
        _screenCols = Math.Clamp(_screenCols, 8, 400);
        ConsoleUi.CheckboxRow("Rows Follow Shape", "st-rows-follow", ref _screenRowsFollow,
            "Picks the rows that give the grid the screen's proportions, so there are no bars.");
        _screenDialog.TrackLast("RowsFollow");
        if (_screenRowsFollow)
        {
            _screenRows = MatchingRows(_screenCols, screenWidth, screenHeight);
            ImGui.BeginDisabled();
        }

        ConsoleUi.DragIntRow("Rows", "st-rows", ref _screenRows, 4, 200, 0.5f);
        _screenRows = Math.Clamp(_screenRows, 4, 200);
        if (_screenRowsFollow)
        {
            ImGui.EndDisabled();
        }

        string name = _screenNameInput.ToString().Trim();
        bool nameFree = name.Length > 0 && TerminalTargetRegistry.IsNameAvailable(name);

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (!nameFree)
        {
            ImGui.BeginDisabled();
        }

        if (ConsoleUi.Button("Create Terminal", ConsoleUi.FullWidth, ConsoleButton.Primary, "st-create") && nameFree)
        {
            CreateOnScreen(name, craft.Vehicle, placement);
        }

        _screenDialog.TrackLast("Create");
        if (!nameFree)
        {
            ImGui.EndDisabled();
        }

        if (!string.IsNullOrEmpty(_screenError))
        {
            ConsoleUi.Gap();
            ConsoleUi.Error(_screenError);
        }

        if (name.Length > 0 && !TerminalTargetRegistry.IsNameAvailable(name))
        {
            return $"A terminal named '{name}' already exists";
        }

        return ScreenUser(craft.Vehicle, placement) is { } user ? $"Covers '{user}', already on this screen" : null;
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
        _screenDialog.Close();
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
        string label = $"{index + 1}. {placement.Part.DisplayName}";
        return ScreenUser(vehicle, placement) is { } user ? $"{label}  (shows '{user}')" : label;
    }
}
