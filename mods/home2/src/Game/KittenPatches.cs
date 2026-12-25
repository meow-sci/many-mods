using System;
using System.Reflection;
using BepuPhysics;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// Lets kittens stand and walk on the drum's floor. To the game a kitten has ground under it only on a planet's terrain, up is
/// away from the planet and standing still is standing still over the planet's surface. For a kitten at the floor these say
/// instead that the floor is ground, up is to the axis and still is moving with the floor. All the rest of the game's
/// walking stays as it is.
/// </summary>
/// <remarks>Run on the thread that solves the bubble or, in steps without contacts, on its jobs: one kitten in each.</remarks>
internal static class KittenPatches
{
    /// <summary>Over the floor, m: a kitten this low, jumping or falling, is judged by the floor and not by the planet.</summary>
    private const double NearFloorM = 10.0;

    /// <summary>
    /// How much of the way to the wanted speed the leg servo goes in one solver step. The game's is about a third, which against
    /// the 0.95 friction between two vehicles (its terrain gives a kitten 0.4) walks a quarter too slow.
    /// </summary>
    private const float TractionGain = 0.9f;

    /// <summary>
    /// How much faster than the game's servo a kitten is turned upright. That friction also pulls its feet back harder than terrain
    /// does; at the game's rate it walks leaning by 28 degrees.
    /// </summary>
    private const float UprightHaste = 3f;

    public static void Apply(Harmony harmony)
    {
        harmony.Patch(Find("BuildKittenLocomotionFacts"), postfix: new HarmonyMethod(typeof(KittenPatches), nameof(AfterFacts)));
        harmony.Patch(Find("AdvanceKittenLocomotion"), prefix: new HarmonyMethod(typeof(KittenPatches), nameof(BeforeAdvance)),
            postfix: new HarmonyMethod(typeof(KittenPatches), nameof(AfterAdvance)));

        static MethodInfo Find(string name) => AccessTools.DeclaredMethod(typeof(PhysicsBubble), name)
                                               ?? throw new MissingMethodException($"PhysicsBubble.{name} not found");
    }

    /// <summary>What magnetic boots pull a kitten to the deck with over the drum's end, m/s^2. They also hold it against the spin.</summary>
    private const double BootPull = 5.0;

    /// <summary>And up to this far from it, m.</summary>
    private const double BootReachM = 3.0;

    /// <summary>A kitten seen from the drum it is in. Vectors are in the physics frame.</summary>
    /// <param name="Slip">Its velocity against the floor.</param>
    /// <param name="Gravity">What presses it to what is under it, m/s^2.</param>
    /// <param name="Stands">On the floor: touching it, or parked there.</param>
    /// <param name="Boots">What its boots do to it, m/s^2: nothing on the drum's floor.</param>
    private readonly record struct Seen(double3 Up, double3 Slip, doubleQuat Body2Phys, double3 Turning, double Gravity, bool Stands, double3 Boots);

    /// <summary>False for a kitten that is not in an elevator or low over a drum's floor or deck, or on a ladder.</summary>
    private static bool TrySee(VehicleUpdateState kitten, ConstraintSim? sim, out Seen seen)
    {
        seen = default;
        if (DrumIndex.IsEmpty || !ParkRegistry.WalkingEnabled || !kitten.IsKitten || kitten.LocomotionState.Mode == LocomotionMode.Ladder) return false;
        if (kitten.Bubble is not { } bubble || ParkRegistry.Get(bubble) is not { Drum: { } drum, Info: { } info } park || Mod.Dims is not { } dims)
            return false;
        ref KinematicStates d = ref drum.Kinematic;
        bool parked = park.Entries.TryGetValue(kitten, out ParkEntry? entry) && entry.IsParked;
        // A parked one is only moved with the drum after this step: it is where its offset says.
        double3 from = parked ? entry!.Offset.Transform(d.Body2Phys) : kitten.Kinematic.PositionPhys - d.PositionPhys;
        double3 inBody = from.Transform(d.Body2Phys.Inverse());
        Vec3 inDrum = (inBody - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
        double radius = DrumFrame.ToCylindrical(inDrum).Radius;
        double height = dims.FloorRadiusM - radius;
        if (ElevatorControl.TryStandIn(info, dims, inDrum, park.Now, out CabinGround cabin))
        {
            // A cabin has the ground that it is, and no boots: its floor carries, wherever it is on its way.
            double3 above = cabin.Up.ToDouble3().Transform(info.Drum2Body).Transform(d.Body2Phys);
            double3 sliding = parked ? double3.Zero : kitten.Kinematic.VelocityPhys - d.VelocityPhys - double3.Cross(d.AngularVelocityPhys, from)
                - cabin.Speed.ToDouble3().Transform(info.Drum2Body).Transform(d.Body2Phys);
            bool isDown = cabin.HeightM <= kitten.GetReadOnlyProps().BoundingSphereRadiusBody + FloorStand.ReachM;
            seen = new Seen(above, sliding, parked ? doubleQuat.Concatenate(entry!.Body2Drum, d.Body2Phys) : kitten.Kinematic.Body2Phys, d.AngularVelocityPhys,
                DrumFrame.SpinGravity(d.AngularVelocityPhys.Length(), radius), isDown && (parked || double3.Dot(sliding, above) < 1.0 && IsPushed(kitten, sim)), double3.Zero);
            return true;
        }
        if (FloorStand.IsOverDeck(dims, inDrum, out double overDeck, out Vec3 deckUp))
        {
            double3 away = deckUp.ToDouble3().Transform(info.Drum2Body).Transform(d.Body2Phys);
            double3 gliding = parked ? double3.Zero : kitten.Kinematic.VelocityPhys - d.VelocityPhys - double3.Cross(d.AngularVelocityPhys, from);
            // On a sled it stands a little higher.
            bool close = overDeck <= kitten.GetReadOnlyProps().BoundingSphereRadiusBody + FloorStand.ReachM + dims.Sleds.LiftM && double3.Dot(gliding, away) < 1.0;
            // After a jump or a ladder the boots bring it back; the jetpack beats them.
            bool pulled = close || overDeck < BootReachM && kitten.LocomotionState.Mode != LocomotionMode.Mmu;
            double3 centre = info.CentreBody.Transform(d.Body2Phys);
            double3 inward = double3.Cross(d.AngularVelocityPhys, double3.Cross(d.AngularVelocityPhys, from - centre));
            seen = new Seen(away, gliding, parked ? doubleQuat.Concatenate(entry!.Body2Drum, d.Body2Phys) : kitten.Kinematic.Body2Phys, d.AngularVelocityPhys,
                BootPull, close && (parked || IsPushed(kitten, sim)), pulled ? inward - BootPull * away : double3.Zero);
            return true;
        }
        if (!(height > 0.0 && height < NearFloorM) || Math.Abs(inDrum.X) > dims.LengthM / 2.0) return false;
        double3 up = (new double3(0, -inDrum.Y, -inDrum.Z) / radius).Transform(info.Drum2Body).Transform(d.Body2Phys);
        double3 slip = parked ? double3.Zero : kitten.Kinematic.VelocityPhys - d.VelocityPhys - double3.Cross(d.AngularVelocityPhys, from);
        bool stands = FloorStand.IsAtFloor(dims, inDrum, kitten.GetReadOnlyProps().BoundingSphereRadiusBody)
                      // Leaving the floor (a jump, PopUps): the contacts of the step before are still listed.
                      && (parked || (double3.Dot(slip, up) < 1.0 && IsPushed(kitten, sim)));
        seen = new Seen(up, slip, parked ? doubleQuat.Concatenate(entry!.Body2Drum, d.Body2Phys) : kitten.Kinematic.Body2Phys, d.AngularVelocityPhys,
            DrumFrame.SpinGravity(d.AngularVelocityPhys.Length(), radius), stands, double3.Zero);
        return true;
    }

    /// <summary>
    /// Whether anything pushed on it in the last step. The solver also lists contacts it only expects: with those a kitten in the
    /// middle of a jump would count as standing, and its jetpack would never start.
    /// </summary>
    private static bool IsPushed(VehicleUpdateState kitten, ConstraintSim? sim)
    {
        if (sim == null) return false;
        ref var contacts = ref sim.Simulation.Bodies[kitten.BepuHandles.Body].Constraints;
        for (int i = 0; i < contacts.Count; i++)
            if (sim.Simulation.Solver.GetAccumulatedImpulseMagnitude(contacts[i].ConnectingConstraintHandle) > 0f) return true;
        return false;
    }

    // ---- W1: what the kitten knows about the ground --------------------------------------------------

    private static void AfterFacts(VehicleUpdateState vehicleState, ConstraintSim? constraintSim, ref LocomotionFacts __result)
    {
        try
        {
            if (!TrySee(vehicleState, constraintSim, out Seen seen)) return;
            Hits.Count(ref Hits.KittenFacts);
            double3 up = seen.Up;
            __result.UpDirPhys = float3.Pack(in up);
            __result.TerrainContact = seen.Stands;
            __result.GroundNormalPhys = seen.Stands ? __result.UpDirPhys : float3.Zero;
            __result.SpeedPhys = (float)seen.Slip.Length();
            __result.TangentialSpeedPhys = (float)(seen.Slip - seen.Up * double3.Dot(seen.Slip, seen.Up)).Length();
            __result.UprightAlignment = (float)double3.Dot(new double3(0, 0, -1).Transform(seen.Body2Phys), seen.Up);
            __result.FaceDownAlignment = -(float)double3.Dot(new double3(1, 0, 0).Transform(seen.Body2Phys), seen.Up);
            __result.GravityMagnitude = (float)seen.Gravity;
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    // ---- W2: around a kitten's step ------------------------------------------------------------------

    /// <summary>The directions it keeps from step to step are in a frame that does not turn: take them along with the drum.</summary>
    private static void BeforeAdvance(VehicleUpdateState vehicleState, ConstraintSim? constraintSim, double deltaTime)
    {
        try
        {
            if (!TrySee(vehicleState, constraintSim, out Seen seen)) return;
            Hits.Count(ref Hits.KittenStep);
            ref LocomotionState state = ref vehicleState.LocomotionState;
            state.UprightDirPhys = Carry(state.UprightDirPhys, seen.Turning, deltaTime);
            state.FacingDirPhys = Carry(state.FacingDirPhys, seen.Turning, deltaTime);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    /// <summary>
    /// The game lets a kitten's legs push as hard as the ground has pushed back, and knows that only of terrain: say the weight.
    /// </summary>
    private static void AfterAdvance(VehicleUpdateState vehicleState, ConstraintSim? constraintSim, double deltaTime)
    {
        try
        {
            if (constraintSim == null || !TrySee(vehicleState, constraintSim, out Seen seen) || !seen.Stands) return;
            vehicleState.KittenServoImpulseBudget = (float)(vehicleState.GetReadOnlyProps().TotalMass * seen.Gravity * deltaTime);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    private static float3 Carry(float3 direction, double3 turning, double seconds)
    {
        if (direction.IsExactlyZero()) return direction;
        double3 carried = FloorStand.Carry(new Vec3(direction.X, direction.Y, direction.Z), turning.ToVec3(), seconds).ToDouble3();
        return float3.Pack(in carried);
    }

    // ---- P3: the legs' servo -------------------------------------------------------------------------

    /// <summary>
    /// The solver drives a kitten to a velocity and an attitude in the physics frame. On the floor both are to be the floor's:
    /// adds the floor's speed and aims ahead of upright by what the drum turns meanwhile.
    /// </summary>
    public static void BeforeSimulate(ConstraintSim sim, BubblePark park, VehicleUpdateState drum, double stepTime)
    {
        double step = stepTime / Math.Max(sim.Simulation.Solver.SubstepCount, 1);
        foreach (ParkEntry entry in park.Entries.Values)
        {
            VehicleUpdateState kitten = entry.Body;
            if (entry.IsParked || !kitten.IsKitten || !TrySee(kitten, sim, out Seen seen)) continue;
            if (!seen.Boots.IsExactlyZero())
            {
                Hits.Count(ref Hits.BootsPulled);
                sim.Simulation.Bodies[kitten.BepuHandles.Body].Velocity.Linear += (stepTime * seen.Boots).ToBepu();
            }
            if (!(kitten.KittenServoImpulseBudget > 0f)) continue;
            ref KittenServoPrecomp servo = ref kitten.KittenServoPrecomp;
            if (servo.LadderActive || !servo.ServoOwnsAngularRate) continue;
            Hits.Count(ref Hits.KittenServo);
            KittenLocomotionTuning tuning = kitten.LocomotionTuning;
            if (servo.MaxTractionDeltaV > 0f)
            {
                double3 floor = kitten.Kinematic.VelocityPhys - seen.Slip;
                floor -= seen.Up * double3.Dot(floor, seen.Up);
                servo.TargetTangentVelocityPhys += floor.ToBepu();
                servo.TractionGain = Math.Max(servo.TractionGain, TractionGain);
                // The game limits both by the planet's gravity.
                servo.MaxTractionDeltaV = Math.Max(servo.MaxTractionDeltaV, (float)(tuning.TractionFrictionCoeff * seen.Gravity * step));
            }
            if (servo.UprightTargetPhys == System.Numerics.Vector3.Zero) continue;
            servo.MaxAngularDeltaOmega = Math.Max(servo.MaxAngularDeltaOmega, (float)(tuning.AngularImpulseBudget * seen.Gravity * step));
            servo.UprightRateGain = Math.Max(servo.UprightRateGain, Math.Min(servo.UprightRateGain * UprightHaste, (float)(0.5 / step)));
            var aim = new Vec3(servo.UprightTargetPhys.X, servo.UprightTargetPhys.Y, servo.UprightTargetPhys.Z);
            aim = FloorStand.ServoAim(aim, seen.Turning.ToVec3(), servo.UprightRateGain, servo.UprightDeadbandRad);
            servo.UprightTargetPhys = aim.ToDouble3().ToBepu();
        }
    }

    // ---- a parked kitten -----------------------------------------------------------------------------

    /// <summary>It keeps looking where it looks while the drum carries it round, so that it wakes with nothing to correct.</summary>
    public static void AfterFollow(ParkEntry entry, VehicleUpdateState drum)
    {
        VehicleUpdateState kitten = entry.Body;
        if (!kitten.IsKitten) return;
        double3 facing = new double3(1, 0, 0).Transform(kitten.Kinematic.Body2Phys), up = new double3(0, 0, -1).Transform(kitten.Kinematic.Body2Phys);
        kitten.LocomotionState.FacingDirPhys = float3.Pack(in facing);
        kitten.LocomotionState.UprightDirPhys = float3.Pack(in up);
        kitten.UpdateData.NewLocomotionState = kitten.LocomotionState;
    }
}
