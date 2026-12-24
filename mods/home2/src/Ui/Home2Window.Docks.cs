using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>
/// The Docks tab: the docking end as one sees it from outside, with its sleds. Pick a sled, then the place it is to go to; the turntable
/// and the sleds in its way follow by themselves. Under it the elevators.
/// </summary>
internal sealed partial class Home2Window
{
    /// <summary>The spokes' length in the plan reaches this far, m.</summary>
    private const float PlanReachM = 128f;

    /// <summary>The sled picked in the plan, by its part; and the free place picked without one.</summary>
    public string? Sled;
    public string? FreePlace;

    private void DrawDocks(Status status)
    {
        ConsoleUi.Section("Docking sleds", first: true);
        if (status.Current is not { } drum)
        {
            ConsoleUi.Hint("Launch a drum first.");
            return;
        }
        if (status.Drums.Count > 1) PickDrum(status);
        DockLine docks = status.Docks;
        SledLine? sled = docks.Sleds.FirstOrDefault(s => s.Id == Sled);
        if (sled == null) Sled = null;
        DrawPlan(drum, docks);
        ConsoleUi.Hint(sled != null ? $"{Name(sled.Place)}, {(sled.HasShip ? "with a ship" : "free")}: now click where it is to go."
            : FreePlace != null ? $"{Name(FreePlace)}: nothing stands there."
            : "Click a sled, then the place it is to go to. Seen from outside.");
        ConsoleUi.Gap();
        ConsoleUi.Readout("Under way", docks.Work, "The turntable turns to the spoke first; a sled in the way makes room by itself.");
        if (docks.Problem is { } problem) ConsoleUi.Warning(problem);
        float third = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("To the hub", third, ConsoleButton.Primary, "h2SledHub", sled is { Place: not "hub" })) WindowActions.SendSled(drum.Id, sled!.Id, "hub");
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("New sled here", third, id: "h2SledNew", enabled: FreePlace != null, tip: "Click a place without a sled first.")) WindowActions.NewSled(drum.Id, FreePlace!);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Stop", third, id: "h2SledStop", enabled: docks.IsBusy, tip: "Forgets what is still to be done. A sled on its way goes on to its next place."))
            WindowActions.StopSleds(drum.Id);
        Failure("docks");
        DrawElevators(drum, docks);
    }

    private void DrawPlan(DrumLine drum, DockLine docks)
    {
        DrumDims dims = Mod.Dims!;
        float full = ConsoleUi.FullWidth, size = Math.Min(full, ImGui.GetFontSize() * 19f), scale = size / 2f / PlanReachM;
        float2 corner = ImGui.GetCursorScreenPos() + new float2((full - size) / 2f, 0f), middle = corner + new float2(size / 2f, size / 2f);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImColor8 Ink(uint colour) => ConsoleStyle.ApplyAlpha(colour);
        // Seen along +X with +Y up, +Z is to the right.
        float2 At(double radius, double deg, double aside = 0.0)
        {
            double a = deg * Math.PI / 180.0;
            return middle + scale * new float2((float)(radius * Math.Sin(a) + aside * Math.Cos(a)), (float)(-radius * Math.Cos(a) + aside * Math.Sin(a)));
        }
        void Bar(double from, double to, double deg, double half, uint colour)
        {
            float2 a = At(from, deg, -half), b = At(to, deg, -half), c = At(to, deg, half), d = At(from, deg, half);
            draw.AddQuadFilled(in a, in b, in c, in d, Ink(colour));
        }

        for (int i = 0; i < dims.SpokeCount; i++)
        {
            double deg = dims.SpokePhaseDeg + i * 360.0 / dims.SpokeCount;
            Bar(0.0, PlanReachM, deg, dims.SpokeWidthM / 2.0, ConsoleStyle.FrameU32);
            float2 number = At(PlanReachM - 7f, deg) - 0.5f * ImGui.CalcTextSize($"{i + 1}");
            draw.AddText(in number, Ink(ConsoleStyle.TextMutedU32), $"{i + 1}");
        }
        draw.AddCircleFilled(in middle, scale * (float)dims.HubRadiusM, Ink(ConsoleStyle.FrameU32), 48);
        draw.AddCircleFilled(in middle, scale * (float)dims.TurntableRadiusM, Ink(ConsoleStyle.InsetU32), 32);
        Bar(-dims.TurntableRadiusM, dims.TurntableRadiusM, docks.TableDeg, 1.5, ConsoleStyle.TextMutedU32);

        // The places first, then the sleds where they really are.
        foreach (SledPlace place in dims.Sleds.Places)
        {
            float2 at = At(place.RadiusM, place.IsHub ? docks.TableDeg : place.AngleDeg);
            float half = 7.5f * scale;
            float2 min = at - new float2(half, half), max = at + new float2(half, half);
            SledLine? here = docks.Sleds.FirstOrDefault(s => s.Place == place.Id);
            if (here == null) draw.AddCircle(in at, 0.7f * half, Ink(FreePlace == place.Id ? ConsoleStyle.ActiveToolU32 : ConsoleStyle.TextMutedU32), 20, 1.5f);
            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton("##h2Place" + place.Id, max - min)) Click(drum, docks, place, here);
            if (ConsoleTrace.Enabled) ConsoleTrace.Record("h2Place-" + place.Id, min, max);
            if (ImGui.IsItemHovered())
            {
                draw.AddRect(in min, in max, Ink(ConsoleStyle.TextLabelU32), 3f);
                ImGui.SetTooltip(Name(place.Id) + (here == null ? ": free" : here.HasShip ? ": sled with a ship" : ": sled, free to dock"));
            }
        }
        foreach (SledLine sled in docks.Sleds)
        {
            float2 a = At(sled.RadiusM - 5.0, sled.AngleDeg, -3.5), b = At(sled.RadiusM + 5.0, sled.AngleDeg, -3.5),
                c = At(sled.RadiusM + 5.0, sled.AngleDeg, 3.5), d = At(sled.RadiusM - 5.0, sled.AngleDeg, 3.5), at = At(sled.RadiusM, sled.AngleDeg);
            draw.AddQuadFilled(in a, in b, in c, in d, Ink(sled.Id == Sled ? ConsoleStyle.ActiveToolU32 : sled.IsLocked ? ConsoleStyle.PositiveU32 : ConsoleStyle.PendingU32));
            if (sled.HasShip) draw.AddCircleFilled(in at, 2.4f * scale, Ink(ConsoleStyle.PanelU32), 16);
        }
        ImGui.SetCursorScreenPos(corner - new float2((full - size) / 2f, 0f));
        ImGui.Dummy(new float2(full, size));
    }

    private void Click(DrumLine drum, DockLine docks, SledPlace place, SledLine? here)
    {
        if (here != null)
        {
            Sled = here.Id == Sled ? null : here.Id;
            FreePlace = null;
        }
        else if (Sled is { } sled && docks.Sleds.Any(s => s.Id == sled))
        {
            WindowActions.SendSled(drum.Id, sled, place.Id);
            Sled = null;
        }
        else FreePlace = FreePlace == place.Id ? null : place.Id;
    }

    private static void DrawElevators(DrumLine drum, DockLine docks)
    {
        ConsoleUi.Section("Elevators");
        ConsoleUi.Hint("Kittens in a cabin take hold of its ladders and ride along: three to a cabin.");
        for (int i = 0; i + 1 < docks.Cabins.Count; i += 2)
        {
            ConsoleUi.BeginWideRow($"Spoke {docks.Cabins[i].Cabin.Spoke}");
            float half = (ConsoleStyle.ContentAvailWidth() - ImGui.GetStyle().ItemSpacing.X) / 2f;
            for (int j = i; j < i + 2; j++)
            {
                var cabin = docks.Cabins[j];
                if (j > i) ConsoleUi.SameLine();
                bool up = cabin.IsMoving ? !cabin.GoesUp : cabin.FloorM > Mod.Dims!.FloorRadiusM / 2.0;
                string side = cabin.Cabin.Side < 0 ? "Left" : "Right";
                string text = cabin.IsMoving ? FormattableString.Invariant($"{side} {(cabin.GoesUp ? "up" : "down")}, {cabin.SecondsLeft:0} s") : $"{side} {(up ? "to the hub" : "to the floor")}";
                if (ConsoleUi.Button(text, half, id: "h2Lift-" + cabin.Cabin.Name, tip: cabin.IsMoving ? "Turns it round." : cabin.Riders > 0 ? $"{cabin.Riders} on board" : null))
                    WindowActions.Elevator(drum.Id, cabin.Cabin.Index, up);
            }
            ConsoleUi.EndWideRow();
        }
        Failure("elevators");
    }

    private static string Name(string place) => place == "hub" ? "The hub" : $"Spoke {place[0]}, {(place.EndsWith("near", StringComparison.Ordinal) ? "inner" : "outer")} place";
}
