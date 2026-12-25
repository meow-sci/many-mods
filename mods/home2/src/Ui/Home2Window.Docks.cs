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
/// The Docks tab: the picked docking end as one sees it from outside, with its spokes and sleds numbered, and for each sled a button for every
/// place it can go to as things are. The turntable follows by itself.
/// </summary>
internal sealed partial class Home2Window
{
    /// <summary>The spokes' length in the plan reaches this far, m.</summary>
    private const float PlanReachM = 172f;

    /// <summary>The sled picked in the plan, by its part; and the free place picked without one.</summary>
    public string? Sled;
    public string? FreePlace;

    private void DrawDocks(Status status)
    {
        ConsoleUi.Section($"Docking sleds, end {End}", first: true);
        if (status.Current is not { } drum)
        {
            ConsoleUi.Hint("Launch a drum first.");
            return;
        }
        if (status.Drums.Count > 1) PickDrum(status);
        PickEnd();
        if (status.Docks.End != End) return; // the next sample has it
        DockLine docks = status.Docks;
        SledLine? sled = docks.Sleds.FirstOrDefault(s => s.Id == Sled);
        if (sled == null) Sled = null;
        DrawPlan(drum, docks);
        ConsoleUi.Hint(FreePlace != null ? $"{StatusFeed.PlaceName(FreePlace)}: nothing stands there."
            : sled != null ? $"Sled {sled.Name}: now click where it is to go."
            : $"End {End}, seen from outside. Node 1 of a spoke is the inner one.");
        if (docks.Problem is { } problem) ConsoleUi.Error(problem);
        foreach (SledLine each in docks.Sleds) DrawSled(drum, each);
        ConsoleUi.Gap();
        ConsoleUi.Readout("Under way", docks.Work, "The turntable turns to the spoke first. A sled stops for whatever is in its way.");
        float half = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("New sled here", half, id: "h2SledNew", enabled: FreePlace != null && docks.Sleds.Count < Mod.Dims!.Sleds.PerEnd,
                tip: "Click a place without a sled first. An end has four sleds at most.")) WindowActions.NewSled(drum.Id, End, FreePlace!);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Stop", half, id: "h2SledStop", enabled: docks.IsBusy || docks.Sleds.Any(s => s.SecondsLeft > 0.0), tip: "Every sled stops on its spoke, and what is still to be done is forgotten."))
            WindowActions.StopSleds(drum.Id, End);
        Failure("docks");
    }

    private const int SledColumns = 3;

    private static int SledRows(DockLine docks) => docks.Sleds.Sum(s => 1 + Math.Max(1, (s.Options.Count + SledColumns - 1) / SledColumns));

    private static void DrawSled(DrumLine drum, SledLine sled)
    {
        string at = sled.IsThere ? StatusFeed.PlaceName(sled.Place) : sled.RadiusM < Mod.Dims!.TurntableRadiusM ? "On the turntable" : $"Near {StatusFeed.PlaceName(sled.Place)}";
        string state = sled.Target is { } target ? FormattableString.Invariant($", goes to {StatusFeed.PlaceName(target)}") : sled.HasShip ? ", with a ship" : "";
        ConsoleUi.Readout($"Sled {sled.Name}", at + state);
        float width = ConsoleUi.ButtonColumn(SledColumns);
        for (int i = 0; i < sled.Options.Count; i++)
        {
            if (i % SledColumns != 0) ConsoleUi.SameLine();
            if (ConsoleUi.Button(StatusFeed.PlaceName(sled.Options[i]), width, id: $"h2Sled{sled.Number}-{sled.Options[i]}")) WindowActions.SendSled(drum.Id, sled.Id, sled.Options[i]);
        }
        if (sled.Options.Count == 0) ConsoleUi.Hint("Other sleds or something on the deck are in its way everywhere.");
    }

    private void DrawPlan(DrumLine drum, DockLine docks)
    {
        DrumDims dims = Mod.Dims!;
        float full = ConsoleUi.FullWidth, size = Math.Min(full, ImGui.GetFontSize() * 19f), scale = size / 2f / PlanReachM;
        float2 corner = ImGui.GetCursorScreenPos() + new float2((full - size) / 2f, 0f), middle = corner + new float2(size / 2f, size / 2f);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImColor8 Ink(uint colour) => ConsoleStyle.ApplyAlpha(colour);
        // In the end's frame, seen along +X with +Y up: +Z is to the right.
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

        void Label(float2 at, string text, uint colour)
        {
            float2 corner = at - 0.5f * ImGui.CalcTextSize(text);
            draw.AddText(in corner, Ink(colour), text);
        }

        for (int i = 0; i < dims.SpokeCount; i++)
        {
            double deg = dims.SpokePhaseDeg + i * 360.0 / dims.SpokeCount;
            Bar(0.0, PlanReachM, deg, dims.SpokeWidthM / 2.0, ConsoleStyle.FrameU32);
            Label(At(PlanReachM - 9f, deg), $"Spoke {i + 1}", ConsoleStyle.TextLabelU32);
        }
        draw.AddCircleFilled(in middle, scale * (float)dims.HubRadiusM, Ink(ConsoleStyle.FrameU32), 48);
        draw.AddCircleFilled(in middle, scale * (float)dims.TurntableRadiusM, Ink(ConsoleStyle.InsetU32), 32);
        Bar(-dims.TurntableRadiusM, dims.TurntableRadiusM, docks.TableDeg, 1.5, ConsoleStyle.TextMutedU32);

        // The places first, then the sleds where they really are.
        foreach (SledPlace place in dims.Sleds.Places)
        {
            float2 at = At(place.RadiusM, place.IsHub ? docks.TableDeg : place.AngleDeg);
            float half = 11f * scale;
            float2 min = at - new float2(half, half), max = at + new float2(half, half);
            SledLine? here = docks.Sleds.FirstOrDefault(s => s.IsThere && s.Place == place.Id);
            if (here == null) draw.AddCircle(in at, 0.7f * half, Ink(FreePlace == place.Id ? ConsoleStyle.ActiveToolU32 : ConsoleStyle.TextMutedU32), 20, 1.5f);
            ImGui.SetCursorScreenPos(min);
            if (ImGui.InvisibleButton("##h2Place" + place.Id, max - min)) Click(drum, docks, place, here);
            if (ConsoleTrace.Enabled) ConsoleTrace.Record("h2Place-" + place.Id, min, max);
            if (ImGui.IsItemHovered())
            {
                draw.AddRect(in min, in max, Ink(ConsoleStyle.TextLabelU32), 3f);
                ImGui.SetTooltip(StatusFeed.PlaceName(place.Id) + (here == null ? ": free" : $": sled {here.Name}{(here.HasShip ? " with a ship" : "")}"));
            }
        }
        foreach (SledLine sled in docks.Sleds)
        {
            // Larger than it is, for its number.
            const double along = 10.0, aside = 8.0;
            float2 a = At(sled.RadiusM - along, sled.AngleDeg, -aside), b = At(sled.RadiusM + along, sled.AngleDeg, -aside),
                c = At(sled.RadiusM + along, sled.AngleDeg, aside), d = At(sled.RadiusM - along, sled.AngleDeg, aside), at = At(sled.RadiusM, sled.AngleDeg);
            draw.AddQuadFilled(in a, in b, in c, in d, Ink(sled.Id == Sled ? ConsoleStyle.ActiveToolU32 : sled.IsLocked ? ConsoleStyle.PositiveU32 : ConsoleStyle.PendingU32));
            if (sled.HasShip) draw.AddQuad(in a, in b, in c, in d, Ink(ConsoleStyle.TextPrimaryU32), 2f);
            Label(at, $"{sled.Number}", ConsoleStyle.PanelU32);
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
}
