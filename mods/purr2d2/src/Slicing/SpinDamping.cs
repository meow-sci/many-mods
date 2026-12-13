using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace Purr2D2.Slicing;

/// <summary>
/// The game's simple drag also brakes a spin, with a torque for the whole physics step. For a thin, light piece one step
/// brakes more than the piece turns: the spin reverses and grows with each step, until the game destroys the piece.
/// This takes back what is more than enough to stop it. Where a step brakes less than that, nothing changes.
/// </summary>
internal static class SpinDamping
{
    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.DeclaredMethod(typeof(PhysicsStates), "ComputeDrag")
            ?? throw new MissingMethodException("KSA's PhysicsStates.ComputeDrag is unavailable."),
        postfix: new HarmonyMethod(typeof(SpinDamping), nameof(TakeBackExcess)));

    private static void TakeBackExcess(in BubbleOrigin origin, in KinematicStates kinematic, in VehicleProperties props,
        in PhysicsEnvironment environment, ref Disturbances disturbances, double3 airVelocityBub, double density, double surfaceArea, double dt)
    {
        if ((.5 * density * airVelocityBub.LengthSquared()).IsNearlyZero()) return; // The game applied nothing.
        var spin = PhysicsStates.GetBodyRates(in origin, in kinematic, in environment);
        double rate = spin.Length(), edge = rate * props.ComputeBoundingSphereRadiusAsmb();
        double applied = .1 * surfaceArea * .5 * density * edge * edge;
        ref readonly var inverse = ref VehiclePropertiesEx.get_TotalInertiaInvBody(in props);
        double most = Enough(rate, Largest(inverse.XX, inverse.YX, inverse.YY, inverse.ZX, inverse.ZY, inverse.ZZ), dt);
        if (applied > most) disturbances.AddPureTorqueBody(spin / rate * (applied - most));
    }

    /// <summary>The torque that stops the spin within the step.</summary>
    internal static double Enough(double rate, double inverseInertia, double dt)
    {
        double most = rate / (inverseInertia * dt);
        return double.IsFinite(most) ? most : double.PositiveInfinity;
    }

    /// <summary>At least the largest inverse moment of inertia about any axis.</summary>
    private static double Largest(double xx, double yx, double yy, double zx, double zy, double zz) =>
        Math.Max(Math.Abs(xx) + Math.Abs(yx) + Math.Abs(zx), Math.Max(Math.Abs(yx) + Math.Abs(yy) + Math.Abs(zy), Math.Abs(zx) + Math.Abs(zy) + Math.Abs(zz)));
}
