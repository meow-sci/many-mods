using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>
/// The window opened from the Mods menu, in the game's console style (shared/ConsoleUi), signature MSC-HOM. Its tabs:
/// Inside (spawn, pop up, what is there, the camera), Docks (sleds), Elevators, Lights (day and searchlights), Drum (launch one, spin it), Balance (its counterweights) and Warp. It draws <see cref="StatusFeed.Now"/> and
/// queues <see cref="WindowActions"/>; it reads and changes no game state itself.
/// </summary>
internal sealed partial class Home2Window
{
    internal const string Signature = "MSC-HOM";

    internal static readonly string[] TabNames = ["Inside", "Docks", "Elevators", "Lights", "Drum", "Balance", "Warp"];

    private const long OutcomeMilliseconds = 8000;

    private static readonly Action Sample = StatusFeed.Sample;

    private readonly ConsoleWindowFit _fit = new() { MinHeightEm = 14f };
    private int _tab;
    private (int Tab, bool Drum, bool Several, string? Failure, bool Notice, bool Debug, int Rows) _shape;
    private bool _notice, _debug;

    public bool Visible { get; private set; }

    /// <summary>Frames drawn since it was opened (the harness reads it).</summary>
    public long DrawnFrames { get; private set; }

    public int Tab
    {
        get => _tab;
        set => _tab = value;
    }

    public void Toggle() => Show(!Visible);

    public void Show(bool visible)
    {
        if (visible && !Visible)
        {
            DrawnFrames = 0;
            StatusFeed.Reset();
            _fit.Request();
        }
        Visible = visible;
    }

    public void Draw()
    {
        if (!Visible) return;
        SimPoint.Enqueue(Sample);
        Status status = StatusFeed.Now;
        if (WindowActions.TakeMade() is { } made) Selected = made;

        ConsoleUi.PlaceFirstUse(0.985f, 0.06f, new float2(1f, 0f));
        bool open = true;
        var (size, condition) = _fit.Next(ConsoleUi.InitialSize(34f, 42f));
        if (!ConsoleStyle.BeginWindow("home2", "HOME2", Signature, ref open, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition))
            return; // it has already ended the window
        try
        {
            DrawnFrames++;
            _fit.MeasureWindow();
            ConsoleStyle.BeginBody("home2-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                _notice = false;
                int tab = _tab;
                if (ConsoleUi.Tabs("h2Tab", TabNames, ref tab)) Tab = tab;
                ConsoleUi.Gap();
                if (Mod.StartupError is { } error) ConsoleUi.Error("HOME2 did not start: " + error);
                else if (_tab == 0) DrawInside(status);
                else if (_tab == 1) DrawDocks(status);
                else if (_tab == 2) DrawElevators(status);
                else if (_tab == 3) DrawLights(status);
                else if (_tab == 4) DrawDrum(status);
                else if (_tab == 5) DrawBalance(status);
                else DrawWarp(status);
                _fit.MeasureBody();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            DrawFooter(status);
            FitShape(status);
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open) Visible = false;
    }

    /// <summary>Asks for a new height when there is more or less to show than in the last frame.</summary>
    private void FitShape(Status status)
    {
        var shape = (_tab, status.Current != null, status.Drums.Count > 1, WindowActions.Last is { IsError: true } last ? last.Text : null, _notice, _debug,
            _tab == 1 ? (status.Docks.Problem != null ? 1 : 0) + 10 * SledRows(status.Docks) : _tab == 3 ? status.Lights.Bodies.Count + 1000 * (int)Daylight.Mode : 0);
        if (shape != _shape) _fit.Request();
        _shape = shape;
    }

    private static void DrawFooter(Status status)
    {
        ConsoleStyle.BeginFooter();
        string text = WindowActions.Last is { IsError: false } last && Environment.TickCount64 - last.At < OutcomeMilliseconds ? last.Text
            : status.Current == null ? "No drum" : $"{status.Parked} parked, {status.Resting + status.Awake} loose";
        ConsoleStyle.FooterStatus(ConsoleUi.Fit(text, ConsoleStyle.ContentAvailWidth()), pending: false);
        ConsoleStyle.EndFooter();
    }

    private const long FlashMilliseconds = 3000, BlinkMilliseconds = 250;

    /// <summary>Why the last button of this section did nothing. A place that is taken blinks before it stays.</summary>
    private static void Failure(string section)
    {
        if (WindowActions.Last is not { IsError: true } last || last.Section != section) return;
        long since = Environment.TickCount64 - last.At;
        bool dim = last.Flash && since < FlashMilliseconds && since / BlinkMilliseconds % 2 == 1;
        if (dim) ImGui.PushStyleVar(ImGuiStyleVar.Alpha, 0.25f * ImGui.GetStyle().Alpha);
        ConsoleUi.Message(last.Text, isError: true);
        if (dim) ImGui.PopStyleVar();
    }

    /// <summary>A dropdown as wide as the window allows, for names that need the room.</summary>
    private static bool Pick<T>(string label, string id, IReadOnlyList<T> items, Func<T, string> name, ref int index, string? tip = null)
    {
        ConsoleUi.BeginWideRow(label);
        bool changed = false;
        if (ConsoleUi.BeginCombo(id, index >= 0 && index < items.Count ? name(items[index]) : "-"))
        {
            for (int i = 0; i < items.Count; i++)
                if (ImGui.Selectable(name(items[i]) + "##" + id + i, i == index) && i != index)
                {
                    index = i;
                    changed = true;
                }
            ConsoleUi.EndCombo();
        }
        ConsoleUi.EndWideRow(tip);
        return changed;
    }

    private static readonly string[] EndNames = ["A", "B"];

    /// <summary>The end that the sleds, the elevators and the docked ship are at: one choice for all of them.</summary>
    public EndId End
    {
        get => StatusFeed.WantedEnd;
        set
        {
            if (value != End) (Sled, FreePlace) = (null, null);
            StatusFeed.WantedEnd = value;
        }
    }

    private void PickEnd()
    {
        int end = (int)End;
        if (ConsoleUi.ChoiceRow("End", "h2End", EndNames, ref end, "The drum's two docking ends are alike, each with its own sleds, turntable and elevators. The letter is on the hull, the sleds and the cabins.")) End = (EndId)end;
    }

    /// <summary>Which drum the window is about, when there is more than one.</summary>
    private static void PickDrum(Status status)
    {
        int index = status.Drum;
        if (Pick("Drum", "h2Drum", status.Drums, d => d.Id, ref index)) StatusFeed.WantedDrum = status.Drums[index].Id;
    }
}
