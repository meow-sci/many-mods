using System.Collections.Concurrent;
using Brutal.Numerics;
using KSA;
using MeowSci.DancePartyLib;

namespace MeowSci.DanceParty;

internal static class Moonwalk
{
    // Only the physics worker for this kitten advances its controller.
    private static readonly ConcurrentDictionary<KittenEva, GlideSpeed> Walkers = new(ReferenceEqualityComparer.Instance);

    public static void Start(KittenEva owner, float duration) => Walkers[owner] = new GlideSpeed(duration);
    public static void Stop(KittenEva owner) => Walkers.TryRemove(owner, out _);
    public static void Clear() => Walkers.Clear();

    // A resting EVA can be on rails with no player input to wake the ground servo.
    public static void Wake(VehicleUpdateState vehicleState, ref bool __result)
    {
        if (!__result && vehicleState.ReadOnlyVehicle is KittenEva kitten &&
            vehicleState.LocomotionState.Mode == LocomotionMode.Grounded && Walkers.ContainsKey(kitten))
            __result = true;
    }

    public static void Glide(VehicleUpdateState vehicleState, double deltaTime)
    {
        ref var command = ref vehicleState.LocomotionCommand;
        if (!command.Active || vehicleState.LocomotionState.Mode != LocomotionMode.Grounded ||
            vehicleState.ReadOnlyVehicle is not KittenEva kitten || !Walkers.TryGetValue(kitten, out var controller) ||
            vehicleState.ManualControlInputs.ThrusterCommandFlags.HasTranslate() || command.JumpImpulse != 0) return;

        // Body +X is the nose. Leave facing, traction and collision response to KSA.
        var forward = float3.Pack(new double3(1, 0, 0).Transform(vehicleState.Kinematic.Body2Phys));
        var up = command.UpDirPhys;
        var tangent = forward - up * float3.Dot(forward, up);
        if (tangent.LengthSquared() <= .0025f) return;
        float speed = controller.Update(vehicleState.LocomotionState.GroundSpeed, (float)deltaTime);
        command.TargetVelocityPhys = tangent.Normalized() * -speed;
    }
}
