using System;
using System.Threading;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Constraints.Contact;
using BepuPhysics.CollisionDetection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;

/// <summary>
/// Kittens stand and walk on vehicles that stand still (docs/complex/integration.md, "Kittens on vehicles"); its own
/// patch with its own switch (<see cref="Drawing.ComplexOptions.KittensOnVehicles"/>), so collision works without it.
/// <para>
/// Why a kitten on a craft counts as falling in the stock game: a kitten is "on the ground" only when its body is in
/// <c>ConstraintSim.BodyHasFreshTerrainContact</c>, which only <c>ConstraintSim.DetectTerrainContact</c> fills, and only
/// for a contact with a static that <c>IsGroundSurfaceFor</c> calls ground (terrain, the pad collider, ground clutter,
/// terrain blocks). A contact between two bodies goes through <c>HandleManifoldForVehiclePair</c> instead, which records
/// part loads and docking and nothing else: no terrain contact, no ground normal, no impulse budget for the kitten's
/// leg servo. So <c>KittenLocomotion</c> sees no ground under a kitten on a hull, keeps it Grounded only for its coyote
/// time and then lets it fall or tumble, and the pair's friction is the stock 0.95 rather than the kitten's traction.
/// </para>
/// <para>
/// The patch: a postfix on <c>ConstraintSim.Simulate</c>, after the step's contacts were found and solved and before the
/// bubble builds each kitten's locomotion facts from them. For each kitten and each vehicle of the simulation that has
/// terrain contact and moves slower than <see cref="StillSpeed"/> in a body-fixed bubble, it looks up their contact
/// constraint in the narrow phase's pair cache; when its normal pushes the kitten within 60 degrees of up, it does for
/// the kitten what <c>DetectTerrainContact</c> does for terrain: marks the body, keeps the constraint's impulse as the
/// leg servo's budget and adds the normal to the ground normal. It runs on the bubble's worker after the solver is done,
/// once per step, never in the narrow phase: the narrow phase's callbacks are small, marked AggressiveInlining and get
/// copied into their callers, so a postfix on them stops running (see <see cref="GroundStatics"/>). Friction between the
/// kitten and the hull stays the stock pair friction (0.95) instead of the kitten's traction, for the same reason.
/// </para>
/// </summary>
internal static class KittensOnVehicles
{
    /// <summary>A vehicle slower than this (m/s, relative to the ground) counts as ground for kittens.</summary>
    public const float StillSpeed = 0.1f;

    private const float MinimumUp = 0.5f; // cos 60 degrees

    private static int _failures, _contacts;

    public static bool Installed { get; private set; }

    public static int Failures => Volatile.Read(ref _failures);

    /// <summary>Kitten-on-vehicle ground contacts seen since start.</summary>
    public static int Contacts => Volatile.Read(ref _contacts);

    public static void Install(Harmony harmony)
    {
        var target = AccessTools.Method(typeof(ConstraintSim), nameof(ConstraintSim.Simulate))
            ?? throw new MissingMethodException("ConstraintSim.Simulate is gone");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(KittensOnVehicles), nameof(AfterSimulate)));
        Installed = true;
    }

    private static void AfterSimulate(ConstraintSim __instance)
    {
        if (!Drawing.ComplexOptions.KittensOnVehicles) return;
        try
        {
            var sim = __instance;
            if (sim.Simulation == null) return;
            foreach (var kitten in sim.HandleToState.Values)
            {
                if (!kitten.IsKitten || kitten.Origin.BubFrame != BubbleFrame.Ccf) continue;
                foreach (var ground in sim.HandleToState.Values)
                {
                    if (ground.IsKitten) continue;
                    if (!ground.GetReadOnlyProps().Situation.HasTerrainContact()) continue;
                    if (ground.Kinematic.VelocityPhys.LengthSquared() > StillSpeed * StillSpeed) continue;
                    Touch(sim, kitten, ground);
                }
            }
        }
        catch
        {
            Interlocked.Increment(ref _failures);
        }
    }

    private static void Touch(ConstraintSim sim, VehicleUpdateState kitten, VehicleUpdateState ground)
    {
        var k = Reference(sim, kitten.BepuHandles.Body);
        var g = Reference(sim, ground.BepuHandles.Body);
        var pair = new CollidablePair(k, g);
        bool kittenIsA = true;
        var mapping = sim.Simulation.NarrowPhase.PairCache.Mapping;
        if (!mapping.TryGetValue(ref pair, out var cached))
        {
            pair = new CollidablePair(g, k);
            kittenIsA = false;
            if (!mapping.TryGetValue(ref pair, out cached)) return;
        }
        var handle = cached.ConstraintHandle;
        var solver = sim.Simulation.Solver;
        if (handle.Value < 0 || !solver.ConstraintExists(handle)) return;
        if (!TryNormal(solver, handle, out var normal)) return;
        // Bepu's normal points from B to A: as the game adds it for terrain, from the ground to the kitten.
        if (!kittenIsA) normal = -normal;
        double3 up = (kitten.Origin.PositionBub + kitten.Kinematic.PositionPhys).NormalizeOrZero();
        if (normal.X * up.X + normal.Y * up.Y + normal.Z * up.Z < MinimumUp) return;

        var body = kitten.BepuHandles.Body;
        sim.BodyHasFreshTerrainContact.Add(body.Value, sim.BufferPool);
        sim.BodyTerrainAccumulatedImpulse[body] = solver.GetAccumulatedImpulseMagnitude(handle);
        ref var props = ref kitten.GetNewProps();
        props.Situation = props.Situation.WithTerrainContact(hasTerrainContact: true);
        kitten.TerrainContactNormalSumPhys += Float3Ex.FromBepu(normal);
        kitten.TerrainContactNormalCount++;
        Interlocked.Increment(ref _contacts);
    }

    private static CollidableReference Reference(ConstraintSim sim, BodyHandle body) =>
        new(sim.Simulation.Bodies[body].Kinematic ? CollidableMobility.Kinematic : CollidableMobility.Dynamic, body);

    /// <summary>The contact normal of a two-body contact constraint (convex: shared; nonconvex: the first contact's).</summary>
    private static bool TryNormal(Solver solver, ConstraintHandle handle, out System.Numerics.Vector3 normal)
    {
        switch (solver.HandleToConstraint[handle.Value].TypeId)
        {
            case 4: solver.GetDescription(handle, out Contact1 c1); normal = c1.Normal; return true;
            case 5: solver.GetDescription(handle, out Contact2 c2); normal = c2.Normal; return true;
            case 6: solver.GetDescription(handle, out Contact3 c3); normal = c3.Normal; return true;
            case 7: solver.GetDescription(handle, out Contact4 c4); normal = c4.Normal; return true;
            case 15: solver.GetDescription(handle, out Contact2Nonconvex n2); normal = n2.Contact0.Normal; return true;
            case 16: solver.GetDescription(handle, out Contact3Nonconvex n3); normal = n3.Contact0.Normal; return true;
            case 17: solver.GetDescription(handle, out Contact4Nonconvex n4); normal = n4.Contact0.Normal; return true;
            default: normal = default; return false;
        }
    }
}
