using Brutal.Numerics;
using HarmonyLib;
using KSA;
using Purr2D2.Slicing;

/// <summary>The game's real drag formula on a spinning piece, step by step, with and without the limit.</summary>
internal static class SpinDampingHostChecks
{
    private delegate void Drag(in BubbleOrigin origin, in KinematicStates kinematic, in VehicleProperties props, in PhysicsEnvironment environment,
        ref Disturbances disturbances, double3 airVelocityBub, double density, double dragCdA, double surfaceArea, double3 locationBody, double dt);

    internal static void Run()
    {
        // A sliver of sheet metal: much surface, hardly any inertia. And a whole tank.
        Check(After(20, inverseInertia: 2000) > 1000, "the game alone spins a thin piece up (if it no longer does, remove SpinDamping)");
        double tank = After(2, inverseInertia: .001f);
        var harmony = new Harmony("purr2d2.tests.spin-damping");
        SpinDamping.Install(harmony);
        try
        {
            Check(After(20, inverseInertia: 2000) < 1, "with the limit a thin piece stops spinning");
            Check(After(2, inverseInertia: .001f) == tank && tank is > 1.9 and < 2, "where the game's brake is not too strong, nothing changes");
            Check(After(0, inverseInertia: 2000) == 0, "a piece that does not spin is left alone");
        }
        finally { harmony.UnpatchAll(harmony.Id); }
    }

    /// <summary>The turn rate about one axis after up to 200 steps.</summary>
    private static double After(double rate, float inverseInertia)
    {
        var props = new VehicleProperties
        {
            Situation = default, MotionlessTime = 0, Draft = 0, InertMassPropsAsmb = default, TotalSurfaceArea = 4,
            BoundingBoxAsmb = new BepuPhysics.Collidables.Box(2, 2, .01f),
        };
        props.TotalMassPropsAsmb.Props.Mass = 5;
        props.TotalMassPropsInvAsmb.Props.Inertia.XX = props.TotalMassPropsInvAsmb.Props.Inertia.YY
            = props.TotalMassPropsInvAsmb.Props.Inertia.ZZ = inverseInertia;
        const double dt = .01;
        var drag = (AccessTools.DeclaredMethod(typeof(PhysicsStates), "ComputeDrag")
            ?? throw new MissingMethodException("PhysicsStates.ComputeDrag")).CreateDelegate<Drag>();
        var origin = BubbleOrigin.CreateZero(null!, default); var environment = new PhysicsEnvironment();
        for (int i = 0; i < 200 && Math.Abs(rate) < 5000; i++)
        {
            var kinematic = new KinematicStates
            {
                PositionPhys = double3.Zero, Body2Phys = doubleQuat.Identity, VelocityPhys = double3.Zero, AngularVelocityPhys = new(rate, 0, 0),
            };
            var disturbances = new Disturbances();
            drag(in origin, in kinematic, in props, in environment, ref disturbances, new(0, 0, 5), 1.2, 0, props.TotalSurfaceArea, double3.Zero, dt);
            rate += disturbances.TorqueBody.X * inverseInertia * dt;
        }
        return Math.Abs(rate);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
