using System;
using System.Threading.Tasks;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.SpacecatSpiff;

/// <summary>SpiffAeroPatches: air never turns an enabled kitten; its drag, and every other torque and vehicle, stay stock.</summary>
internal static class AeroChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("Aero: " + message);
    }

    public static void Run()
    {
        var harmony = new Harmony("spiff.fixture.aero");
        var controller = new SpiffController();
        SpiffController.Instance = controller;
        PartTree spiff = Tree(new KittenEva()), eva = Tree(new KittenEva()), vessel = Tree(new Vehicle());
        controller.Enabled.Add((KittenEva)spiff.OwningVehicle!);

        var others = double3.Cross(PhysicsStates.ThrustArm, PhysicsStates.Thrust) + PhysicsStates.ChuteTorque;
        var stock = others + PhysicsStates.AirTorque;
        for (int cycle = 0; cycle < 2; cycle++)
        {
            SpiffAeroPatches.Apply(harmony);
            Torque(spiff, others, "an enabled kitten keeps thrust and parachute torque only");
            Torque(eva, stock, "another kitten keeps the air torque");
            Torque(vessel, stock, "a vessel keeps the air torque");
            Torque(null, stock, "a body without parts keeps the air torque, also right after a Spacecat Spiff");

            // Physics workers step different vehicles at the same time.
            Parallel.For(0, 2000, i => Torque(i % 2 == 0 ? spiff : vessel, i % 2 == 0 ? others : stock, "per worker"));

            SpiffAeroPatches.Remove(harmony);
            Torque(spiff, stock, "removal restores the air torque");
        }
        SpiffAeroPatches.Apply(harmony);
        controller.Enabled.Clear();
        Torque(spiff, stock, "back to EVA restores the air torque");
        SpiffAeroPatches.Remove(harmony);
        SpiffController.Instance = null;
        Console.WriteLine("PASS: air drag without air torque for enabled kittens only");
    }

    private static PartTree Tree(Vehicle owner)
    {
        owner.Parts.OwningVehicle = owner;
        return owner.Parts;
    }

    private static void Torque(PartTree? parts, double3 expected, string message)
    {
        var actual = new PhysicsStates().ComputeDerivatives(0.02, parts);
        Require((actual.TorqueBody - expected).Length() < 1e-9, $"{message}: {actual.TorqueBody} instead of {expected}");
        Require((actual.ForceBody - PhysicsStates.Drag - PhysicsStates.Thrust).Length() < 1e-9, "drag and thrust forces stay");
    }
}
