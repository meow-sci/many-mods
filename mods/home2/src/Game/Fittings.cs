using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The drum's sub-parts that the code moves and that are nothing but a picture: turntable, elevators, searchlight heads, the light bar's
/// pieces, and the few lit lights that are put over the painted ones where they are due. Once a frame at the simulation point.
/// </summary>
internal static class Fittings
{
    /// <summary>In the drum's hull, between the floor and the outer skin.</summary>
    private static readonly double3 Hidden = new(0.0, 226.0, 0.0);

    /// <summary>From one searchlight station to the middles of the two pieces of the light bar after it, m.</summary>
    private const double FirstPieceM = 13.0, SecondPieceM = 37.0;

    private sealed class Piece(Part? part)
    {
        private double3 _at = new(double.NaN);
        private doubleQuat _turned = doubleQuat.Identity;

        public void Put(double3 at, doubleQuat turned)
        {
            if (part == null) return;
            if (!at.Equals(_at)) part.PositionParentAsmb = _at = at;
            if (!turned.Equals(_turned)) part.Asmb2ParentAsmb = _turned = turned;
        }

        public void Hide() => Put(Hidden, doubleQuat.Identity);
    }

    private sealed class State
    {
        public required Piece Table;
        public required Piece[] Cabins, Ladders, Heads, Strips, RoadLights, TubeLights;
        public required MotionLights Motion;

        /// <summary>Where each body was when it moved last.</summary>
        public readonly Dictionary<Vehicle, Vec3> Marks = [];
    }

    private static readonly ConditionalWeakTable<Part, State> States = [];
    private static readonly HashSet<int> Near = [];
    private static RoadLightMap? _roads;

    public static void Reset() => States.Clear();

    /// <summary>Lit lights in the roads, and how many are due.</summary>
    public static (int Lit, int Due) RoadLightsOf(DrumInfo info)
        => States.TryGetValue(info.Part, out State? state) ? (state.Motion.Slots.Count(s => s >= 0), state.Motion.Due) : (0, 0);

    public static void Frame()
    {
        if (DrumIndex.IsEmpty || Mod.Dims is not { } dims) return;
        double now = Universe.GetElapsedSeconds();
        foreach (Vehicle drum in DrumIndex.Vehicles)
        {
            if (drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
            if (!States.TryGetValue(info.Part, out State? state)) States.Add(info.Part, state = Find(info.Part, dims));
            state.Table.Put(new double3(-dims.SpokeOuterX, 0, 0), About(SledControl.TableDeg(info.Part, now)));
            ShowCabins(state, info, dims, now);
            ShowHeads(state, drum, dims);
            ShowStrips(state, dims, now);
            ShowRoadLights(state, drum, dims, now);
            ShowTubeLights(state, drum, dims);
        }
    }

    private static State Find(Part drum, DrumDims dims)
    {
        var parts = new Dictionary<string, Part>();
        foreach (Part sub in drum.SubParts) parts[sub.Id] = sub;
        var state = new State
        {
            Table = new Piece(parts.GetValueOrDefault("Turntable")),
            Cabins = All("Cabin"), Ladders = All("Ladder"), Heads = All("Head"), Strips = All("Strip"), RoadLights = All("RoadLight"), TubeLights = All("TubeLight"),
            Motion = new MotionLights(dims.LitRoadLights),
        };
        foreach (Piece light in state.RoadLights) light.Hide();
        return state;

        Piece[] All(string kind)
        {
            var found = new List<Piece>();
            while (parts.TryGetValue($"{kind}-{found.Count}", out Part? sub)) found.Add(new Piece(sub));
            return [.. found];
        }
    }

    private static doubleQuat About(double deg) => doubleQuat.CreateFromAxisAngle(double3.UnitX, deg * Math.PI / 180.0);

    private static void ShowCabins(State state, DrumInfo info, DrumDims dims, double now)
    {
        foreach (ElevatorCabin cabin in ElevatorCabin.All(dims))
        {
            if (cabin.Index >= state.Cabins.Length) return;
            double corner = ElevatorControl.CornerM(info, cabin.Index, now);
            // Up to the axis, and out of the end as it is modelled; the two sides have a model each.
            doubleQuat turned = About(cabin.AngleDeg + 180.0);
            state.Cabins[cabin.Index].Put(new CabinPoint(0, 0, cabin.Side * (dims.Elevators.NearM + dims.Elevators.FarM) / 2.0)
                .InDrum(dims, cabin.AngleDeg, corner).ToDouble3(), turned);
            // A ladder's rungs look away from the spoke.
            doubleQuat ladder = cabin.Side < 0 ? turned : doubleQuat.Concatenate(doubleQuat.CreateFromAxisAngle(double3.UnitY, Math.PI), turned);
            for (int i = 0; i < CabinLadders.PerCabin; i++)
                if (cabin.Index * CabinLadders.PerCabin + i < state.Ladders.Length)
                    state.Ladders[cabin.Index * CabinLadders.PerCabin + i].Put(CabinLadders.Foot(dims.Elevators, i, cabin.Side).InDrum(dims, cabin.AngleDeg, corner).ToDouble3(), ladder);
        }
    }

    /// <summary>Heads look straight out, or at what they light.</summary>
    private static void ShowHeads(State state, Vehicle drum, DrumDims dims)
    {
        SpotlightHead[] heads = Spotlights.HeadsOf(dims);
        for (int i = 0; i < Math.Min(heads.Length, state.Heads.Length); i++)
        {
            Vec3 ahead = Spotlights.AheadOf(drum, i) ?? heads[i].Outward, along = new(1, 0, 0);
            Vec3 side = Vec3.Cross(along, ahead);
            if (side.Length < 1e-3) side = Vec3.Cross(along, heads[i].Outward);
            side = 1.0 / side.Length * side;
            double3 x = ahead.ToDouble3(), y = side.ToDouble3();
            state.Heads[i].Put(heads[i].Lamp.ToDouble3(), Convert.FromAxes(x, y, double3.Cross(x, y)));
        }
    }

    private static void ShowStrips(State state, DrumDims dims, double now)
    {
        // In tenths of a degree: smooth to the eye, and most frames move nothing.
        doubleQuat turned = About(Math.Round(Daylight.Cycle.NoonDeg(now), 1));
        SpotlightRow row = dims.Spotlights;
        for (int i = 0; i < state.Strips.Length; i++)
        {
            // One beyond the last station at each end, two between each pair.
            double x = i == 0 ? row.FirstM - FirstPieceM
                : row.FirstM + (i - 1) / 2 * row.SpacingM + ((i & 1) == 1 ? FirstPieceM : SecondPieceM);
            state.Strips[i].Put(new double3(x, 0, 0), turned);
        }
    }

    private static void ShowRoadLights(State state, Vehicle drum, DrumDims dims, double now)
    {
        _roads ??= new RoadLightMap(dims, dims.RoadLights);
        Near.Clear();
        foreach (Vehicle body in InsideSpawner.LooseIn(drum))
        {
            Vec3 at = Readout.Of(body, drum).Position;
            if (state.Marks.TryGetValue(body, out Vec3 was) && (at - was).Length < MotionLights.MotionM) continue;
            // New in the drum counts as moving.
            state.Marks[body] = at;
            _roads.Near(at, MotionLights.ReachM + body.BoundingSphereRadiusBody, Near);
        }
        foreach (Vehicle gone in state.Marks.Keys.Where(v => v.IsDisposed).ToArray()) state.Marks.Remove(gone);
        if (!state.Motion.Update(now, Near)) return;
        for (int i = 0; i < state.RoadLights.Length; i++)
        {
            int light = i < state.Motion.Slots.Length ? state.Motion.Slots[i] : -1;
            if (light < 0) state.RoadLights[i].Hide();
            else state.RoadLights[i].Put(_roads.Lights[light].Place.ToDouble3(), About(_roads.Lights[light].Angle * 180.0 / Math.PI));
        }
    }

    private static void ShowTubeLights(State state, Vehicle drum, DrumDims dims)
    {
        if (BalanceControl.View(drum) is not { } view) return;
        int next = 0;
        for (int i = 0; i < view.Rods.Count; i++)
        {
            WeightRod rod = view.Rods[i];
            if (!rod.IsAlongAxis) continue;
            foreach (double x in dims.TubeLights.Nearest(view.Places[i]))
                if (next < state.TubeLights.Length) state.TubeLights[next++].Put(rod.At(x).ToDouble3(), About(rod.AngleDeg));
        }
    }
}
