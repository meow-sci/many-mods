using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepuUtilities;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>A mass at a place in the drum that is only a number, to see the counterweights work.</summary>
internal readonly record struct TestLoad(double MassKg, double X, double Radius, double AngleDeg);

/// <summary>What the counterweights of one drum do.</summary>
/// <param name="Rest">What was left to balance with all weights at rest, and <paramref name="Now"/> what is with them where they are.</param>
/// <param name="AtBest">What will be when they have got to their targets: more than nothing when a weight is at the end of its rod.</param>
/// <param name="SwayM">How far a wobble moves the drum's ends from the middle of their way, and <paramref name="Damping"/> whether the weights are taking it out.</param>
internal sealed record BalanceView(IReadOnlyList<WeightRod> Rods, double[] Places, double[] Targets, bool Moving, double LoadKg,
    TestLoad Test, Balance.Left Rest, Balance.Left Now, Balance.Left AtBest, double SwayM, bool Damping)
{
    /// <summary>Metres off, at the worst place, that count as balanced.</summary>
    public const double BalancedM = 0.01;

    public bool IsSaturated => AtBest.OffsetM > BalancedM || AtBest.TiltM > BalancedM;
}

/// <summary>
/// Slides the counterweights so that the drum, with all that is attached to it, keeps turning about its own axis. The game has one mass
/// for a part, set when it is made: here that of the drum is written anew as the weights move.
/// </summary>
/// <remarks>
/// Planned and written on the main thread at the simulation point. A weight that moves in a free body changes no angular momentum and
/// not the course of the centre of mass, so the hull shifts the other way by itself; what turns with it is corrected by
/// the bubble's thread at the park tick (<see cref="Tick"/>).
/// </remarks>
internal static class BalanceControl
{
    /// <summary>
    /// How far a weight slides before the drum's mass is written again. Every write shifts the hull at once, so small steps are smooth ones:
    /// this is less than a frame's slide at 1x, and moves the hull by 0.003 mm for 1,000 t.
    /// </summary>
    private const double WriteStepM = 0.004;

    /// <summary>Targets that differ by less stay as they are: burning fuel does not keep the weights running.</summary>
    private const double DeadbandM = 0.05;
    private const int LoadFrames = 30;

    /// <summary>How fast a test load comes on, kg/s: as if it were let down, so that it bumps nothing.</summary>
    private const double TestKgPerSecond = 50_000.0;

    private sealed class State
    {
        public double[] Places = [], Targets = [], Written = [];

        /// <summary>What <see cref="WobbleDamper"/> adds to the targets.</summary>
        public double[] Offsets = [];
        public Part?[] Weights = [], Lamps = [];
        public MassSum Load;
        public TestLoad Test, TestTarget;
        public int PartCount, Age;
        public double Time;
        public bool Moving;
        public readonly WobbleDamper Damper = new();
        public BalanceView? View;
        public readonly ConcurrentQueue<MassMove> Moves = new();
    }

    /// <param name="Shift">What to add to a place measured from the centre of mass, in the vehicle's body frame.</param>
    private readonly record struct MassMove(Moments Before, Moments After, double3 Shift, float MassBefore, float MassAfter);

    private static readonly ConditionalWeakTable<Part, State> States = [];
    private static bool _isOn = true;

    /// <summary>Off: the weights go back to rest.</summary>
    public static bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value) return;
            _isOn = value;
            foreach (var (_, state) in States) state.Age = LoadFrames;
        }
    }

    public static void Reset()
    {
        States.Clear();
        _isOn = true;
    }

    public static BalanceView? View(Vehicle drum)
        => DrumIndex.TryGet(drum, out DrumInfo info) && States.TryGetValue(info.Part, out State? state) ? state.View : null;

    /// <summary>At the simulation point only. 0 kg takes the load away.</summary>
    public static void SetTest(Vehicle drum, TestLoad load)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info) || !States.TryGetValue(info.Part, out State? state)) throw new ArgumentException($"{drum.Id} holds no drum");
        if (!double.IsFinite(load.MassKg) || load.MassKg < 0.0) throw new ArgumentException("the load's mass must be 0 or more");
        state.TestTarget = load;
    }

    // ---- main thread, at the simulation point ---------------------------------------------------------

    /// <summary>After <see cref="DrumIndex.Refresh"/>, which it repeats when it has moved a centre of mass.</summary>
    public static void Frame()
    {
        if (DrumIndex.IsEmpty || Mod.Dims is not { } dims) return;
        bool written = false;
        double now = Universe.GetElapsedSeconds();
        foreach (Vehicle vehicle in DrumIndex.Vehicles)
            if (!vehicle.IsDisposed && DrumIndex.TryGet(vehicle, out DrumInfo info)) written |= Advance(vehicle, info, dims, now);
        if (written) DrumIndex.Refresh();
    }

    private static bool Advance(Vehicle vehicle, DrumInfo info, DrumDims dims, double now)
    {
        WeightSystem system = dims.Counterweights;
        bool isNew = !States.TryGetValue(info.Part, out State? state);
        if (state == null)
        {
            state = new State { Time = now, Places = Balance.AtRest(system.Rods), Written = Balance.AtRest(system.Rods) };
            state.Weights = system.Rods.Select(r => SubPart(info.Part, "Weight-" + r.Id)).ToArray();
            state.Lamps = system.Rods.Select(r => SubPart(info.Part, "Lamp-" + r.Id)).ToArray();
            States.Add(info.Part, state);
        }
        double seconds = Math.Max(now - state.Time, 0.0);
        state.Time = now;

        // The load as it was written last, for what the weights do on top of it.
        bool testMoved = AdvanceTest(state, seconds);
        if (isNew || testMoved || info.PartCount != state.PartCount || ++state.Age >= LoadFrames)
        {
            state.Age = 0;
            state.PartCount = info.PartCount;
            state.Load = Attached(vehicle, info);
            double[] best = _isOn ? Balance.Solve(system.Rods, Others(state, dims), dims.LengthM / 2.0) : Balance.AtRest(system.Rods);
            if (isNew || Far(best, state.Targets, DeadbandM)) state.Targets = best;
        }
        // A drum that comes into the game, from a save too, has its weights where they belong.
        Damp(vehicle, info, state, dims, isNew ? 0.0 : seconds);
        double[] goal = system.Rods.Select((r, i) => Math.Clamp(state.Targets[i] + state.Offsets[i], r.MinM, r.MaxM)).ToArray();
        bool moved = isNew ? Far(goal, state.Places, 0.0) : Balance.Slide(state.Places, goal, system.SlewMps * seconds);
        if (isNew) state.Places = goal;
        state.Moving = Far(state.Places, goal, 0.0);
        if (moved || isNew) Show(state, system);

        bool write = testMoved || Far(state.Places, state.Written, WriteStepM) || (!state.Moving && Far(state.Places, state.Written, 0.0));
        if (write) Write(vehicle, info, state, dims, keepsMomentum: !isNew);
        if (write || state.View == null || state.Age == 0) state.View = Look(state, dims);
        return write;
    }

    /// <summary>
    /// Where the weights have to be beside their targets to take a wobble out. By the inertia the game turns the drum with: the sums here
    /// take what is docked for points, which would look like a wobble of centimetres.
    /// </summary>
    private static void Damp(Vehicle vehicle, DrumInfo info, State state, DrumDims dims, double seconds)
    {
        double[] off = state.Places.Select((at, i) => at - state.Targets[i]).ToArray();
        state.Offsets = state.Damper.Advance(dims.Counterweights.Rods, dims.Counterweights.SlewMps, InDrum(HeavyInertia.Of(in vehicle.GetPhysicsStates().Props), info),
            vehicle.BodyRates.Transform(info.Drum2Body.Inverse()).ToVec3(), dims.LengthM / 2.0, off, !state.Moving, seconds, _isOn);
    }

    /// <summary>A craft's inertia in the axes of its drum.</summary>
    private static Moments InDrum(Moments inertia, DrumInfo info)
    {
        Vec3 x = double3.UnitX.Transform(info.Drum2Body).ToVec3(), y = double3.UnitY.Transform(info.Drum2Body).ToVec3(), z = double3.UnitZ.Transform(info.Drum2Body).ToVec3();
        Vec3 ix = inertia.Apply(x), iy = inertia.Apply(y), iz = inertia.Apply(z);
        return new Moments(Vec3.Dot(x, ix), Vec3.Dot(y, ix), Vec3.Dot(y, iy), Vec3.Dot(z, ix), Vec3.Dot(z, iy), Vec3.Dot(z, iz));
    }

    private static bool AdvanceTest(State state, double seconds)
    {
        if (state.Test == state.TestTarget || !(seconds > 0.0)) return false;
        TestLoad was = state.Test, to = state.TestTarget;
        // To another place: off here first, then on there.
        bool samePlace = was with { MassKg = 0 } == to with { MassKg = 0 } || was.MassKg == 0.0;
        double wanted = samePlace ? to.MassKg : 0.0, reach = TestKgPerSecond * seconds;
        double mass = was.MassKg + Math.Clamp(wanted - was.MassKg, -reach, reach);
        state.Test = (samePlace ? to : was) with { MassKg = mass };
        return true;
    }

    /// <summary>The drum without its weights, the test load and all that is attached.</summary>
    private static MassSum Others(State state, DrumDims dims)
    {
        MassSum sum = Own(state, dims);
        MassSum load = state.Load;
        sum.Mass += load.Mass;
        sum.First += load.First;
        sum.About += load.About;
        return sum;
    }

    private static MassSum Own(State state, DrumDims dims)
    {
        MassSum sum = dims.Hull();
        if (state.Test.MassKg > 0.0)
            sum.Add(state.Test.MassKg, DrumFrame.FromCylindrical(new Cylindrical(state.Test.X, state.Test.Radius, state.Test.AngleDeg * Math.PI / 180.0)));
        return sum;
    }

    private static void Write(Vehicle vehicle, DrumInfo info, State state, DrumDims dims, bool keepsMomentum)
    {
        WeightRod[] rods = dims.Counterweights.Rods;
        MassSum others = Others(state, dims);
        MassSum before = Balance.With(rods, state.Written, others), after = Balance.With(rods, state.Places, others);
        MassSum own = Balance.With(rods, state.Places, Own(state, dims));
        Moments about = own.AboutCentre();
        info.Part.SetInertMassPropertiesAsmb(new OffsetMassProperties
        {
            Offset = float3.Pack(own.Centre.ToDouble3()),
            Props = new MassProperties
            {
                Mass = (float)own.Mass,
                Inertia = new Symmetric3x3
                {
                    XX = (float)about.XX, YX = (float)about.YX, YY = (float)about.YY, ZX = (float)about.ZX, ZY = (float)about.ZY, ZZ = (float)about.ZZ,
                },
            },
        });
        double3 centre = vehicle.CenterOfMassAsmb;
        float mass = vehicle.TotalMass;
        vehicle.Parts.RefreshStaticMass();
        // As Vehicle.UpdateAfterPartTreeModification, without what a new shape needs.
        PhysicsStates states = vehicle.GetPhysicsStatesMutable();
        states.Props.InertMassPropsAsmb = vehicle.Parts.ComputeInertMassPropertiesAsmb();
        states.Props.RecomputeMassProperties(vehicle.Parts.SubstanceStores, vehicle.Parts.Moles.States);
        vehicle.FlightComputer.ReadUpdatedVehicleConfiguration(vehicle);
        state.Written = (double[])state.Places.Clone();
        if (keepsMomentum)
            state.Moves.Enqueue(new MassMove(before.AboutCentre(), after.AboutCentre(), centre - vehicle.CenterOfMassAsmb, mass, vehicle.TotalMass));
        Hits.Count(ref Hits.MassWritten);
    }

    /// <summary>All parts but the drum with what is in their tanks, in the drum's frame.</summary>
    private static MassSum Attached(Vehicle vehicle, DrumInfo info)
    {
        var sum = new MassSum();
        double3 origin = info.Part.PositionVehicleAsmb;
        doubleQuat toDrum = info.Drum2Body.Inverse();
        foreach (InertMass inert in vehicle.Parts.Modules.Get<InertMass>())
        {
            if (inert.Parent == info.Part) continue;
            Add(inert.MassPropertiesAsmb.Props, inert.Parent.PositionVehicleAsmb + double3.Unpack(in inert.MassPropertiesAsmb.Offset).Transform(inert.Parent.Asmb2VehicleAsmb));
        }
        foreach (ISubstanceStore store in vehicle.Parts.SubstanceStores)
        {
            OffsetMassProperties filled = store.ComputeMassPropertiesVehicleAsmb(vehicle.Parts.Moles.States);
            if (filled.Props.Mass > 0f) Add(filled.Props, double3.Unpack(in filled.Offset));
        }
        return sum;

        void Add(in MassProperties props, double3 at)
        {
            // Next to where it sits its own shape is nothing, so which way it faces does not matter.
            double own = (props.Inertia.XX + (double)props.Inertia.YY + props.Inertia.ZZ) / 3.0;
            sum.Add(props.Mass, (at - origin).Transform(toDrum).ToVec3(), new Moments(own, 0, own, 0, 0, own));
        }
    }

    private static BalanceView Look(State state, DrumDims dims)
    {
        WeightRod[] rods = dims.Counterweights.Rods;
        MassSum others = Others(state, dims);
        double half = dims.LengthM / 2.0;
        return new BalanceView(rods, (double[])state.Places.Clone(), state.Targets, state.Moving, state.Load.Mass, state.Test,
            Balance.Of(rods, Balance.AtRest(rods), others, half), Balance.Of(rods, state.Places, others, half), Balance.Of(rods, state.Targets, others, half),
            state.Damper.SwayM, state.Damper.IsActive);
    }

    private static bool Far(double[] a, double[] b, double than)
    {
        for (int i = 0; i < a.Length; i++)
            if (Math.Abs(a[i] - b[i]) > than) return true;
        return false;
    }

    private static Part? SubPart(Part drum, string key)
    {
        foreach (Part sub in drum.SubParts)
            if (sub.Id == key) return sub;
        return null;
    }

    private static void Show(State state, WeightSystem system)
    {
        for (int i = 0; i < system.Rods.Length; i++)
        {
            double3 at = system.Rods[i].At(state.Places[i]).ToDouble3();
            if (state.Weights[i] is { } weight) weight.PositionParentAsmb = at;
            if (state.Lamps[i] is { } lamp) lamp.PositionParentAsmb = at;
        }
    }

    // ---- the bubble's thread, at the park tick --------------------------------------------------------

    /// <summary>Before the drum's spin is used for anything: takes in how its mass has moved since the last tick.</summary>
    public static void Tick(VehicleUpdateState drum, DrumInfo info, BubblePark park)
    {
        if (!States.TryGetValue(info.Part, out State? state) || state.Moves.IsEmpty) return;
        ref KinematicStates k = ref drum.Kinematic;
        doubleQuat drum2Phys = doubleQuat.Concatenate(info.Drum2Body, k.Body2Phys);
        Vec3 rates = k.AngularVelocityPhys.Transform(drum2Phys.Inverse()).ToVec3();
        while (state.Moves.TryDequeue(out MassMove move))
        {
            rates = Balance.Keep(move.Before, move.After, rates);
            foreach (ParkEntry entry in park.Entries.Values)
            {
                // One parked against another mass still is let go for it.
                if (!entry.IsParked || entry.DrumMass != move.MassBefore) continue;
                entry.Offset += move.Shift;
                entry.DrumCentre += move.Shift;
                entry.DrumMass = move.MassAfter;
            }
        }
        k.AngularVelocityPhys = rates.ToDouble3().Transform(drum2Phys);
        // On rails the drum turns by this one.
        drum.UpdateData.NewBodyRates = drum.GetReadOnlyStates().GetBodyRates();
    }
}
