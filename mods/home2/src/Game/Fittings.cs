using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;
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

    /// <summary>From a lamp to the light over it, m.</summary>
    private const double OverRoadM = 0.6, OverTubeM = 0.8;

    private static readonly float3 RoadColour = new(1.0f, 0.93f, 0.80f), RedColour = new(1.0f, 0.03f, 0.02f);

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

    /// <param name="At">A little over the lamp.</param>
    private readonly record struct Glow(double3 At);

    private sealed class State
    {
        public required Piece Table;
        public required Piece[] Cabins, Ladders, Heads, Strips, RoadLights, TubeLights;
        public required MotionLights Motion;

        /// <summary>What shines on what is round it, in the drum's frame.</summary>
        public readonly List<Glow> Glows = [];
        public readonly List<Glow> Reds = [];

        /// <summary>Where each body was when it moved last.</summary>
        public readonly Dictionary<Vehicle, Vec3> Marks = [];
    }

    private static readonly ConditionalWeakTable<Part, State> States = [];
    private static readonly HashSet<int> Near = [];
    private static RoadLightMap? _roads;

    public static void Reset() => States.Clear();

    /// <summary>Lit lights in the roads, and how many are due.</summary>
    public static (int Lit, int Due) RoadLightsOf(DrumInfo info)
        => States.TryGetValue(info.Part, out State? state) ? (2 * state.Motion.Slots.Count(s => s >= 0), 2 * state.Motion.Due) : (0, 0);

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

    /// <summary>
    /// While the game collects the lights of a frame: a small light over each lit lamp. The game's own glow is white and lights nothing,
    /// so the red of the lamps on the tubes is all from here.
    /// </summary>
    public static void Submit(IViewport view, Camera camera)
    {
        foreach (Vehicle drum in DrumIndex.Vehicles)
        {
            if (drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info) || !States.TryGetValue(info.Part, out State? state)) continue;
            double4x4 drum2Ego = info.ToEgo(drum, camera);
            Shine(state.Glows, RoadColour, 1.6f, 7f, 150.0);
            Shine(state.Reds, RedColour, 2.5f, 8f, 700.0);

            void Shine(List<Glow> glows, float3 colour, float intensity, float range, double seenM)
            {
                foreach (Glow glow in glows)
                {
                    double3 at = glow.At.Transform(drum2Ego);
                    if (at.Length() < seenM) Program.LightSystem.CreateLightInstance(Light.CreatePointLight(at, range, colour, intensity), view);
                }
            }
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
            Motion = new MotionLights(dims.LitRoadLights / 2),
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
        state.Glows.Clear();
        for (int i = 0; i < state.RoadLights.Length; i++)
        {
            int pair = i / 2 < state.Motion.Slots.Length ? state.Motion.Slots[i / 2] : -1;
            if (pair < 0) state.RoadLights[i].Hide();
            else
            {
                (_, double angle, Vec3 place) = i % 2 == 0 ? _roads.Pairs[pair].One : _roads.Pairs[pair].Other;
                state.RoadLights[i].Put(place.ToDouble3(), About(angle * 180.0 / Math.PI));
                state.Glows.Add(new Glow((place - OverRoadM * new Vec3(0, Math.Cos(angle), Math.Sin(angle))).ToDouble3()));
            }
        }
    }

    private static void ShowTubeLights(State state, Vehicle drum, DrumDims dims)
    {
        if (BalanceControl.View(drum) is not { } view) return;
        int next = 0;
        state.Reds.Clear();
        for (int i = 0; i < view.Rods.Count; i++)
        {
            WeightRod rod = view.Rods[i];
            if (!rod.IsAlongAxis) continue;
            double aside = dims.Counterweights.Cover.RoofHalfWidthM + dims.TubeLights.InsetM;
            foreach (double x in dims.TubeLights.Nearest(view.Places[i]))
            {
                if (next >= state.TubeLights.Length) return;
                state.TubeLights[next++].Put(rod.At(x).ToDouble3(), About(rod.AngleDeg));
                double a = rod.AngleDeg * Math.PI / 180.0, r = dims.FloorRadiusM - dims.Counterweights.Cover.RoofHeightM - OverTubeM;
                state.Reds.Add(new Glow(new double3(x, r * Math.Cos(a) - aside * Math.Sin(a), r * Math.Sin(a) + aside * Math.Cos(a))));
            }
        }
    }
}
