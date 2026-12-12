using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.TheDish.Core;
using MeowSci.TheDish.Game;
using MeowSci.Ui;

namespace MeowSci.TheDish.Ui;

/// <summary>
/// The window opened from the Mods menu: what the dish does, where it points, how its link is. One dish at a time, the
/// flown vessel's first. Console style (shared/ConsoleUi), signature MSC-DSH. Texts are rebuilt four times a second,
/// not every frame. Game thread only.
/// </summary>
internal sealed class DishWindow
{
    internal const string Signature = "MSC-DSH";
    internal const string EditorButton = "Make a Orbital Parkes in Editor";

    private const string EditorTip = "The big one with engines and solar panels, ready to launch. Straight up at 70 m/s, "
        + "lean over from 25 km, second sequence at 45 km, the four Sea engines off at 125 t.";

    private const long TextMilliseconds = 250;

    internal static readonly string[] ModeLabels = ["Track", "Stow", "Manual"];

    private readonly DishController _controller;
    private readonly ConsoleWindowFit _fit = new() { MinHeightEm = 14f };
    private readonly List<string> _names = new();
    private Dish? _selected;
    private Vehicle? _flown;
    private bool _hadDish;
    private long _textAt;
    private string _azimuth = "", _zenith = "", _target = "", _status = "", _via = "", _hops = "", _range = "",
        _relaying = "", _battery = "", _footer = "";
    private bool _footerBusy;

    public DishWindow(DishController controller) => _controller = controller;

    public bool Visible { get; private set; }

    /// <summary>Frames the window was drawn (the harness reads it).</summary>
    public long DrawnFrames { get; private set; }

    /// <summary>Control centres in game-window pixels, for the harness's <c>ui.pointer</c>.</summary>
    public Dictionary<string, float2> UiPoints { get; } = new();

    /// <summary>The dish the window shows, or null when there is none.</summary>
    public Dish? Selected => _selected;

    public void Toggle() => Show(!Visible);

    public void Show(bool visible)
    {
        Visible = visible;
        DrawnFrames = 0;
        _textAt = 0;
        if (visible) _fit.Request();
    }

    public void Draw()
    {
        if (!Visible) return;
        using var zone = DishProfiler.Cpu(CpuRow.Window);
        Select();
        ConsoleUi.PlaceFirstUse(0.78f, 0.18f, new float2(1f, 0f));
        bool open = true;
        var (size, condition) = _fit.Next(ConsoleUi.InitialSize(26f, 34f));
        if (!ConsoleStyle.BeginWindow("the-dish", "THE DISH", Signature, ref open, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition))
            return; // it has already ended the window
        try
        {
            DrawnFrames++;
            _fit.MeasureWindow();
            ConsoleStyle.BeginBody("the-dish-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                if (_selected is { } dish) DrawDish(dish);
                else ConsoleUi.Hint(Program.IsEditorOpen ? "Dishes wake up on the launch pad." : "No dish in this universe. Sad.");
                DrawEditorButton();
                _fit.MeasureBody();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            if (_selected != null) ConsoleStyle.FooterStatus(_footer, _footerBusy);
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open) Visible = false;
    }

    /// <summary>Keeps a live dish selected: the flown vessel's when the player changes vessel, else the first.</summary>
    private void Select()
    {
        IReadOnlyList<Dish> dishes = _controller.Dishes;
        Vehicle? flown = Program.ControlledVehicle;
        bool live = false;
        Dish? onFlown = null;
        for (int i = 0; i < dishes.Count; i++)
        {
            if (ReferenceEquals(dishes[i], _selected)) live = true;
            if (onFlown == null && flown != null && ReferenceEquals(dishes[i].Vehicle, flown)) onFlown = dishes[i];
        }
        Dish? before = _selected;
        if (!ReferenceEquals(flown, _flown) && onFlown != null) _selected = onFlown;
        else if (!live) _selected = onFlown ?? (dishes.Count > 0 ? dishes[0] : null);
        _flown = flown;
        if (!ReferenceEquals(before, _selected)) _textAt = 0;
        bool has = _selected != null;
        if (has != _hadDish) _fit.Request();
        _hadDish = has;
    }

    private void DrawDish(Dish dish)
    {
        long now = Environment.TickCount64;
        if (now - _textAt >= TextMilliseconds)
        {
            _textAt = now;
            BuildTexts(dish);
        }

        IReadOnlyList<Dish> dishes = _controller.Dishes;
        ConsoleUi.Section("Pointing", first: true);
        if (dishes.Count > 1)
        {
            int index = 0;
            for (int i = 0; i < dishes.Count; i++)
                if (ReferenceEquals(dishes[i], dish)) index = i;
            if (_names.Count == dishes.Count && ConsoleUi.ComboRow("Dish", "the-dish-pick", _names, ref index))
            {
                _selected = dishes[index];
                _textAt = 0;
            }
            Track("Dish");
        }
        else ConsoleUi.Readout("Vessel", dish.Vehicle.Id);

        ConsoleWidgets.BeginRow("Mode");
        float2 corner = ImGui.GetCursorScreenPos();
        float width = ConsoleStyle.ContentAvailWidth(), height = ConsoleStyle.FrameHeightPx;
        int picked = ConsoleWidgets.Segmented("the-dish-mode", ModeLabels, (int)dish.Mode);
        for (int i = 0; i < ModeLabels.Length; i++)
            Track(ModeLabels[i], corner + new float2(width * (i + 0.5f) / ModeLabels.Length, height * 0.5f));
        EndControlRow();
        if (picked >= 0 && picked != (int)dish.Mode)
        {
            _controller.SetMode(dish, (DishMode)picked);
            _textAt = 0;
        }

        // The same rows in every mode, so nothing below them moves when the mode changes.
        if (dish.Mode == DishMode.Manual) DrawManual(dish);
        else
        {
            ConsoleUi.Readout("Azimuth", _azimuth);
            ConsoleUi.Readout("Zenith angle", _zenith);
        }
        ConsoleUi.Readout("Target", dish.Mode == DishMode.Track ? _target : "-");
        bool real = _controller.RealParkesSpeed;
        if (ConsoleUi.CheckboxRow("Real Parkes speed", "the-dish-real", ref real, "24 deg/min round, 10 deg/min tilt."))
            _controller.RealParkesSpeed = real;
        Track("RealSpeed");

        ConsoleUi.Section("Link");
        ConsoleUi.Readout("Status", _status);
        ConsoleUi.Readout("Via", _via);
        ConsoleUi.Readout("Hops", _hops);
        ConsoleUi.Readout("Range used", _range);
        ConsoleUi.Readout("Relaying for", _relaying);
        ConsoleUi.Readout("Battery", _battery);
    }

    private void DrawEditorButton()
    {
        ConsoleUi.Section("Space program");
        if (ConsoleUi.Button(EditorButton, ConsoleUi.FullWidth, id: "the-dish-orbital", enabled: OrbitalParkes.CanOpen,
                tip: EditorTip) && OrbitalParkes.OpenInEditor())
            Visible = false; // it would hang in front of the craft
        Track("OrbitalParkes");
    }

    private void DrawManual(Dish dish)
    {
        float azimuth = (float)(dish.Manual.Azimuth / DishPointing.DegreesToRadians);
        float zenith = (float)(dish.Manual.Zenith / DishPointing.DegreesToRadians);
        ConsoleWidgets.BeginRow("Azimuth");
        bool changed = ConsoleWidgets.SliderFloat("the-dish-az", ref azimuth, 0f, 360f, _azimuth, "360.0 deg",
            pending: dish.Drive.IsMoving);
        Track("Azimuth");
        EndControlRow();
        ConsoleWidgets.BeginRow("Zenith angle");
        changed |= ConsoleWidgets.SliderFloat("the-dish-ze", ref zenith, 0f, (float)DishPointing.MaxZenithDegrees, _zenith,
            "360.0 deg", pending: dish.Drive.IsMoving);
        Track("Zenith");
        EndControlRow();
        if (!changed) return;
        _controller.PointAt(dish, new DishAngles(Math.Min(azimuth, 359.999f) * DishPointing.DegreesToRadians,
            zenith * DishPointing.DegreesToRadians));
    }

    /// <summary>
    /// Ends a row as high as a readout. The game's slider and its segmented switch leave the cursor higher than its value
    /// text does, which would make their rows shorter.
    /// </summary>
    private static void EndControlRow()
    {
        ImGui.SetCursorScreenPos(ConsoleWidgets.RowMin);
        ImGui.Dummy(new float2(0f, ConsoleStyle.FrameHeightPx));
        ConsoleWidgets.EndRow();
    }

    private void BuildTexts(Dish dish)
    {
        _names.Clear();
        foreach (Dish each in _controller.Dishes)
            _names.Add(each.Index == 0 ? each.Vehicle.Id : $"{each.Vehicle.Id} #{each.Index + 1}");

        const double deg = DishPointing.DegreesToRadians;
        DishAngles angles = dish.Drive.Angles;
        _azimuth = $"{angles.Azimuth / deg:0.0} deg";
        _zenith = $"{angles.Zenith / deg:0.0} deg";
        _target = dish.Target == DishTarget.None ? "None" : dish.TargetName ?? "?";

        LinkReadout link = LinkReadout.Of(dish);
        _status = StatusText(link.Signal);
        _via = !link.Connected ? "-" : link.FirstHop.ToVehicle?.Id ?? link.FirstHop.ToStation?.Key ?? "-";
        _hops = link.Connected ? link.Signal.Hops.ToString() : "-";
        _range = link.Connected ? $"{Percent(link.RangeUsed)} of {Distance(link.FirstHop.Range)}" : "-";
        _relaying = link.Relaying == 1 ? "1 craft" : $"{link.Relaying} craft";
        _battery = $"{link.ChargeFraction * 100.0:0}%, {Hours(link.RelaySeconds)} of relay";

        bool moving = dish.Drive.IsMoving;
        _footerBusy = moving;
        _footer = Doing(dish);
    }

    /// <summary>What the dish is up to, in two words.</summary>
    internal static string Doing(Dish dish)
        => dish.Stow.Active ? "Stowed for flight"
            : dish.Drive.IsMoving ? "Slewing"
            : dish.Mode == DishMode.Stow ? "Stowed"
            : dish.Mode == DishMode.Manual ? "Holding"
            : dish.Target == DishTarget.None ? "Listening"
            : dish.BelowLimit ? "Target below limit"
            : "On target";

    private static string StatusText(CommsSignal signal)
    {
        if (!Universe.Rules.RequireSignal) return "Not required";
        return signal.Status switch
        {
            SignalStatus.Connected => "Connected",
            SignalStatus.NotTracked => "Not tracked yet",
            SignalStatus.Occluded => signal.Occluder is { } body ? $"Blocked by {body.Id}" : "Blocked",
            SignalStatus.RelayUnpowered => "Relay has no power",
            SignalStatus.NoAntenna => "No antenna",
            _ => "Out of range",
        };
    }

    private static string Percent(double fraction)
        => fraction > 0.0 && fraction < 0.001 ? "<0.1%" : $"{fraction * 100.0:0.#}%";

    private static string Distance(double meters) => DistanceReference.ToNearest(meters, stackalloc char[64]).ToString();

    private static string Hours(double seconds)
        => seconds >= 3600.0 ? $"{seconds / 3600.0:0.0} h" : $"{seconds / 60.0:0} min";

    private void Track(string key)
    {
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Track(key, (min + max) * 0.5f);
    }

    private void Track(string key, float2 center) => UiPoints[key] = center - ImGui.GetMainViewport().Pos;
}
