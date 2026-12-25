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
/// slices, and the lit lights that are put over the painted ones where they are due. Once a frame at the simulation point.
/// </summary>
internal static class Fittings
{
    /// <summary>In the drum's hull, between the floor and the outer skin.</summary>
    private static readonly double3 Hidden = new(0.0, 226.0, 0.0);

    /// <summary>How far into the hull the safety lights sink that are off, m.</summary>
    private const double SunkM = 2.0;

    /// <summary>The nearest safety lights shine on what is round them: no further than this from the camera, m, and no more.</summary>
    private const double SafetySeenM = 45.0;
    private const int MostSafetyGlows = 32;

    /// <summary>
    /// The light of a lamp on the beams at the ends: so much at the hub, in the game's units. It is brightest towards the hub and
    /// fades to the edge of the cone, or the spoke near the lamp would be burnt out before the hub was lit. The range is in ways to the hub.
    /// </summary>
    private const double EndLight = 3.5, EndRange = 1.4, EndEdgeDeg = 7.5, EndSeenM = 5000.0;
    private const float EndNearM = 0.4f;

    /// <summary>From a lamp to the light over it, m.</summary>
    private const double OverRoadM = 0.6, OverTubeM = 0.8;

    private static readonly float3 RoadColour = new(1.0f, 0.93f, 0.80f), EndColour = new(0.93f, 0.97f, 1.0f), RedColour = new(1.0f, 0.03f, 0.02f);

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
        /// <summary>By <see cref="EndId"/>.</summary>
        public required Piece[] Tables;

        /// <summary>By <see cref="ElevatorCabin.Slot"/>, and so many ladders to each.</summary>
        public required Piece[] Cabins, Ladders;
        public required Piece[] Heads, Strips, RoadLights, TubeLights, Safety;
        public required bool[] IsSafe;
        public required MotionLights Motion;

        /// <summary>What shines on what is round it, in the drum's frame.</summary>
        public readonly List<Glow> Glows = [];
        public readonly List<Glow> Reds = [];
        public readonly List<Glow> SafetyGlows = [];

        /// <summary>Where each body was when it moved last.</summary>
        public readonly Dictionary<Vehicle, Vec3> Marks = [];
    }

    private static readonly ConditionalWeakTable<Part, State> States = [];
    private static readonly HashSet<int> Near = [];
    private static RoadLightMap? _roads;

    public static void Reset() => States.Clear();

    /// <summary>How many slices of the safety lights are on.</summary>
    public static int SafetySlicesOf(DrumInfo info) => States.TryGetValue(info.Part, out State? state) ? state.IsSafe.Count(on => on) : 0;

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
            foreach (DrumEnd end in DrumEnd.Both(dims))
                PutAt(end, state.Tables[(int)end.Id], new Vec3(-dims.SpokeOuterX, 0, 0), About(SledControl.TableDeg(info.Part, end, now)));
            ShowCabins(state, info, dims, now);
            ShowHeads(state, drum, dims);
            ShowStrips(state, dims, now);
            ShowSafetyLights(state, now);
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
            Vec3 eye = EyeIn(drum2Ego);
            Shine(SafetyGlows(state, eye), RoadColour, 1.6f, 7f, 150.0);
            LightEnds(view, eye, drum2Ego);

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

    /// <summary>The camera's place in the drum's frame: it is the origin of what the game draws in.</summary>
    private static Vec3 EyeIn(double4x4 drum2Ego)
    {
        double3 middle = double3.Zero.Transform(drum2Ego);
        double Along(double3 axis) => -double3.Dot(middle, axis.Transform(drum2Ego) - middle);
        return new Vec3(Along(double3.UnitX), Along(double3.UnitY), Along(double3.UnitZ));
    }

    private static List<Glow> SafetyGlows(State state, Vec3 eye)
    {
        state.SafetyGlows.Clear();
        if (!Daylight.SafetyLights || _roads == null) return state.SafetyGlows;
        Near.Clear();
        _roads.Near(eye, SafetySeenM, Near);
        double slice = 2.0 * Math.PI / state.IsSafe.Length;
        foreach (RoadLight light in Near.Select(i => _roads.Pairs[i].Safety).OrderBy(l => (l.Place - eye).Length))
        {
            double turns = light.Angle / (2.0 * Math.PI);
            if (!state.IsSafe[Math.Min((int)((turns - Math.Floor(turns)) * 2.0 * Math.PI / slice), state.IsSafe.Length - 1)]) continue;
            state.SafetyGlows.Add(Over(light));
            if (state.SafetyGlows.Count == MostSafetyGlows) break;
        }
        return state.SafetyGlows;
    }

    private static Glow Over(RoadLight light) => new((light.Place - OverRoadM * new Vec3(0, Math.Cos(light.Angle), Math.Sin(light.Angle))).ToDouble3());

    /// <summary>The lamps on the beams over the ends of the spokes, for whoever sees that end from outside.</summary>
    private static void LightEnds(IViewport view, Vec3 eye, in double4x4 drum2Ego)
    {
        DrumDims dims = Mod.Dims!;
        int side = Math.Sign(eye.X);
        if (Math.Abs(eye.X) < dims.SpokeInnerX || eye.Length > EndSeenM) return;
        // Aimed at the hub. The lamps' shades have an opening in the outline of the spoke and the hub, and the shadows cut the light to it.
        var hub = new Vec3(side * dims.SpokeOuterX, 0, 0);
        double3 to = hub.ToDouble3().Transform(drum2Ego);
        foreach (Vec3 lamp in EndLamps.Of(dims, side))
        {
            double far = (hub - lamp).Length;
            double3 from = lamp.ToDouble3().Transform(drum2Ego);
            Light light = Light.CreateSpotLight(from, (to - from).NormalizeOrZero(), (float)(EndRange * far), (float)(EndEdgeDeg * Math.PI / 180.0), 0f, EndColour,
                (float)(EndLight * far * far), ELightFlags.CastsShadows | ELightFlags.SoftShadows);
            // The game takes a hundredth of the range, which is beyond the shade.
            light.NearPlane = EndNearM;
            Program.LightSystem.CreateLightInstance(light, view);
        }
    }

    private static State Find(Part drum, DrumDims dims)
    {
        var parts = new Dictionary<string, Part>();
        foreach (Part sub in drum.SubParts) parts[sub.Id] = sub;
        var state = new State
        {
            Tables = [new Piece(parts.GetValueOrDefault("Turntable")), new Piece(parts.GetValueOrDefault("TurntableB"))],
            Cabins = [.. All("Cabin"), .. All("CabinB")], Ladders = [.. All("Ladder"), .. All("LadderB")], Heads = All("Head"), Strips = All("Strip"), RoadLights = All("RoadLight"), TubeLights = All("TubeLight"), Safety = All("Safety"),
            IsSafe = new bool[dims.SafetySlices],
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

    /// <summary>Puts a piece where it is in the frame of an end.</summary>
    private static void PutAt(DrumEnd end, Piece piece, Vec3 place, doubleQuat turned)
        => piece.Put(end.Turn(place).ToDouble3(), doubleQuat.Concatenate(turned, DrumInfo.HalfTurn(end)));

    private static void ShowCabins(State state, DrumInfo info, DrumDims dims, double now)
    {
        foreach (ElevatorCabin cabin in ElevatorCabin.All(dims))
        {
            if (cabin.Slot >= state.Cabins.Length) return;
            double corner = ElevatorControl.CornerM(info, cabin.Slot, now);
            // Up to the axis, and out of the end as it is modelled; the two sides have a model each.
            doubleQuat turned = About(cabin.AngleDeg + 180.0);
            PutAt(cabin.End, state.Cabins[cabin.Slot], new CabinPoint(0, 0, cabin.Side * dims.Elevators.MiddleM).InEnd(dims, cabin.AngleDeg, corner), turned);
            // A ladder's rungs look away from the spoke.
            doubleQuat ladder = cabin.Side < 0 ? turned : doubleQuat.Concatenate(doubleQuat.CreateFromAxisAngle(double3.UnitY, Math.PI), turned);
            for (int i = 0; i < CabinLadders.PerCabin; i++)
                if (cabin.Slot * CabinLadders.PerCabin + i < state.Ladders.Length)
                    PutAt(cabin.End, state.Ladders[cabin.Slot * CabinLadders.PerCabin + i], CabinLadders.Foot(dims.Elevators, i, cabin.Side).InEnd(dims, cabin.AngleDeg, corner), ladder);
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
        DayCycle day = Daylight.Now;
        // In tenths of a degree: smooth to the eye, and most frames move nothing. Lit all round it need not turn at all.
        double noon = day.LitDeg < 360.0 ? Math.Round(day.NoonDeg(now), 1) : 0.0;
        for (int i = 0; i < state.Strips.Length; i++)
        {
            if (day.LitDeg > 0.0) state.Strips[i].Put(double3.Zero, About(noon + dims.SunStrip.SliceAt(i, day.LitDeg)));
            // Its face is a radius out from its middle.
            else state.Strips[i].Put(Hidden - new double3(0, dims.SunStrip.RadiusM, 0), doubleQuat.Identity);
        }
    }

    /// <summary>A slice of the safety lights is in its place where it is dark, else in the hull under it.</summary>
    private static void ShowSafetyLights(State state, double now)
    {
        for (int i = 0; i < state.Safety.Length; i++)
        {
            double middle = (i + 0.5) * 360.0 / state.Safety.Length, a = middle * Math.PI / 180.0;
            bool on = Daylight.SafetyLights && Daylight.IsDark(middle, now);
            state.Safety[i].Put(on ? double3.Zero : new double3(0, SunkM * Math.Cos(a), SunkM * Math.Sin(a)), doubleQuat.Identity);
            state.IsSafe[i] = on;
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
            _roads.Near(at, MotionLights.ReachM, Near);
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
                RoadLight light = i % 2 == 0 ? _roads.Pairs[pair].One : _roads.Pairs[pair].Other;
                state.RoadLights[i].Put(light.Place.ToDouble3(), About(light.Angle * 180.0 / Math.PI));
                state.Glows.Add(Over(light));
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
