#if RECOVERY_TEST
using System.Text.Json;
using System.Text.Json.Nodes;
using BepuPhysics;
using KSA;

namespace MeowSci.PreGame.Rovers;

internal static class RecoveryTestProbe
{
    private static RecoveryRequest? _armed;
    private static Solver? _impulseSolver;
    private static int _invalidImpulsesInjected;
    private sealed record RecoveryRequest(Vehicle Vehicle, bool KeepInjecting);

    [AgentCommand("rover.recoveryTest",
        Summary = "Test build only: arm one native readback fault and observe recovery.",
        Params = ["id:string! - rover", "inject:bool - inject NaN on its next awake native readback",
            "repeat:bool - continue injecting to exercise the paused fallback", "stop:bool - disarm injection",
            "suspendSolver:bool - leave this rover in its solver-faulted state",
            "nativeTarget:string - inject the readback fault into a stock vehicle instead",
            "invalidImpulse:bool - invalidate the next cached constraint location read for this rover's solver"])]
    internal static string Command(string parameters)
    {
        using var json = JsonDocument.Parse(parameters);
        var p = json.RootElement;
        string id = p.GetProperty("id").GetString() ?? "";
        var rover = RoverRegistry.Published.FirstOrDefault(r => r.Vehicle.Id == id)
            ?? throw new ArgumentException($"No rover {id}.");
        if (p.TryGetProperty("stop", out var stop) && stop.GetBoolean()) Volatile.Write(ref _armed, null);
        if (p.TryGetProperty("inject", out var inject) && inject.GetBoolean())
        {
            var target = rover.Vehicle;
            if (p.TryGetProperty("nativeTarget", out var native))
            {
                if (Universe.CurrentSystem is not { } system || native.GetString() is not { } nativeId
                    || !system.All.TryGet(nativeId, out var item) || item is not Vehicle stock)
                    throw new ArgumentException($"No vehicle {native.GetString()}.");
                target = stock;
            }
            Volatile.Write(ref _armed, new RecoveryRequest(target, p.TryGetProperty("repeat", out var repeat) && repeat.GetBoolean()));
        }
        if (p.TryGetProperty("suspendSolver", out var suspend) && suspend.GetBoolean()) rover.SuspendSolverForTest();
        if (p.TryGetProperty("invalidImpulse", out var impulse) && impulse.GetBoolean())
        {
            var solver = rover.UpdateState?.Bubble?.ConstraintSim?.Simulation.Solver
                ?? throw new InvalidOperationException($"No native solver for {id}.");
            Volatile.Write(ref _impulseSolver, solver);
        }
        return new JsonObject
        {
            ["checkpoint"] = rover.Recovery.HasCheckpoint,
            ["recovered"] = rover.Recovery.Recovered,
            ["needsPlayer"] = rover.Recovery.AwaitingPlayer,
            ["powerOn"] = rover.PowerOn,
            ["solverSuspended"] = rover.SwitchedOff,
            ["bubbleMembers"] = rover.Vehicle.BubbleVehicleCount,
            ["invalidImpulsesInjected"] = Volatile.Read(ref _invalidImpulsesInjected),
            ["invalidImpulsesRejected"] = ContactImpulseGuard.Rejected,
        }.ToJsonString();
    }

    internal static void BeforeImpulseRead(Solver solver, ref ConstraintLocation location)
    {
        if (!ReferenceEquals(Volatile.Read(ref _impulseSolver), solver)
            || Interlocked.CompareExchange(ref _impulseSolver, null, solver) != solver) return;
        location.BatchIndex = int.MaxValue;
        Interlocked.Increment(ref _invalidImpulsesInjected);
    }

    internal static void BeforeReadback(ConstraintSim __instance, VehicleUpdateState vehicleState)
    {
        var request = Volatile.Read(ref _armed);
        if (request == null || !ReferenceEquals(request.Vehicle, vehicleState.ReadOnlyVehicle)) return;
        var body = __instance.Simulation.Bodies[vehicleState.BepuHandles.Body];
        if (!body.Awake) return;
        if (!request.KeepInjecting && Interlocked.CompareExchange(ref _armed, null, request) != request) return;
        body.Velocity.Angular.X = float.NaN;
    }
}
#endif
