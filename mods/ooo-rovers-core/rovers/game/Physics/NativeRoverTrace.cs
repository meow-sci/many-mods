using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using BepuPhysics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Opt-in history of native motion on either side of the mod and Bepu steps. Keeps the first failed bubble.</summary>
internal static class NativeRoverTrace
{
    internal enum Point { BeforeRovers, BeforeNative, AfterNative, AfterRovers, FailedReadback }

    private const int Capacity = 512;
    private static Capture? _capture;

    private sealed class Capture
    {
        public readonly Entry[] History = new Entry[Capacity];
        public int Count;
        public int Frozen;
        public int Errors;
        public int FailedBubble;
    }

    private readonly record struct Body(string? Id, int Handle, Vector3 Position, Quaternion Rotation,
        Vector3 Velocity, Vector3 Spin, bool Awake, int Constraints, float InverseMass, Vector3 BoundsMin, Vector3 BoundsMax);

    private readonly record struct Entry(int Number, int Bubble, Point At, double Time, double Dt,
        int Vehicles, int Awake, int Invalid, int Missing, Body Watch, Body Fastest, Body Spinning, Body Bad);

    internal static bool IsRecording => Volatile.Read(ref _capture) is { Frozen: 0 };

    internal static void Sample(ConstraintSim sim, Point at, double time, double dt, VehicleUpdateState? watched = null)
    {
        if (Volatile.Read(ref _capture) is not { Frozen: 0 } capture) return;
        try
        {
            int bubble = RuntimeHelpers.GetHashCode(sim);
            if (at == Point.FailedReadback)
            {
                if (Interlocked.CompareExchange(ref capture.Frozen, 2, 0) != 0) return;
                capture.FailedBubble = bubble;
            }
            var bodies = sim.Simulation.Bodies;
            Body fastest = default, spinning = default, bad = default, watchedBody = default;
            float fastestSquared = -1, mostSpinSquared = -1;
            int awake = 0, invalid = 0, missing = 0;
            foreach (var (handle, state) in sim.HandleToState)
            {
                if (!bodies.BodyExists(handle)) { missing++; continue; }
                BodyReference reference = bodies[handle];
                var motion = reference.MotionState;
                var bounds = reference.BoundingBox;
                var body = new Body(state.ReadOnlyVehicle.Id, handle.Value, motion.Pose.Position, motion.Pose.Orientation,
                    motion.Velocity.Linear, motion.Velocity.Angular, reference.Awake, reference.Constraints.Count, reference.LocalInertia.InverseMass,
                    bounds.Min, bounds.Max);
                if (body.Awake) awake++;
                if (ReferenceEquals(watched, state)) watchedBody = body;
                if (!Finite(body.Position) || !Finite(body.Velocity) || !Finite(body.Spin) || !float.IsFinite(body.Rotation.LengthSquared()))
                {
                    if (invalid++ == 0) bad = body;
                    continue;
                }
                float speed = body.Velocity.LengthSquared(), spin = body.Spin.LengthSquared();
                if (speed > fastestSquared) { fastestSquared = speed; fastest = body; }
                if (spin > mostSpinSquared) { mostSpinSquared = spin; spinning = body; }
            }
            int n = Interlocked.Increment(ref capture.Count);
            capture.History[(n - 1) % Capacity] = new Entry(n, bubble, at, time, dt, sim.HandleToState.Count,
                awake, invalid, missing, watchedBody, fastest, spinning, bad);
        }
        catch (Exception)
        {
            Interlocked.Increment(ref capture.Errors);
        }
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [AgentCommand("rover.nativeTrace",
        Summary = "Record native vehicle motion before and after rover handling and KSA's constraint step. Freezes at the first failed readback.",
        Params = ["start:bool - clear and arm", "stop:bool - freeze", "tail:int - return at most this many recent boundaries"])]
    internal static string Command(string parameters)
    {
        using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        JsonElement p = json.RootElement;
        var capture = Volatile.Read(ref _capture);
        if (p.TryGetProperty("start", out var start) && start.GetBoolean())
        {
            capture = new Capture();
            Volatile.Write(ref _capture, capture);
        }
        if (capture == null) return "{\"recording\":false,\"samples\":0,\"faulted\":false}";
        if (p.TryGetProperty("stop", out var stop) && stop.GetBoolean()) Interlocked.CompareExchange(ref capture.Frozen, 1, 0);

        int tail = p.TryGetProperty("tail", out var count) ? Math.Clamp(count.GetInt32(), 0, Capacity) : 24;
        bool faulted = capture.Frozen == 2;
        var checks = new JsonArray();
        int high = capture.Count;
        for (int n = Math.Max(1, high - Capacity + 1); n <= high; n++)
        {
            Entry entry = capture.History[(n - 1) % Capacity];
            if (entry.Number != n || (faulted && entry.Bubble != capture.FailedBubble)) continue;
            if (checks.Count == tail && tail > 0) checks.RemoveAt(0);
            if (tail == 0) break;
            checks.Add(new JsonObject
            {
                ["point"] = entry.At.ToString(), ["stepAt"] = entry.Time, ["dt"] = entry.Dt, ["bubble"] = entry.Bubble,
                ["vehicles"] = entry.Vehicles, ["awake"] = entry.Awake, ["invalid"] = entry.Invalid, ["missing"] = entry.Missing,
                ["fastest"] = Describe(entry.Fastest), ["spinning"] = Describe(entry.Spinning),
                ["firstInvalid"] = Describe(entry.Bad), ["readback"] = Describe(entry.Watch),
            });
        }
        return new JsonObject
        {
            ["recording"] = capture.Frozen == 0, ["samples"] = capture.Count, ["faulted"] = faulted,
            ["errors"] = capture.Errors, ["tail"] = checks,
        }.ToJsonString();
    }

    private static JsonObject? Describe(Body body) => body.Id == null ? null : new JsonObject
    {
        ["id"] = body.Id, ["handle"] = body.Handle, ["awake"] = body.Awake, ["constraints"] = body.Constraints,
        ["inverseMass"] = Number(body.InverseMass), ["position"] = Values(body.Position),
        ["rotation"] = new JsonArray(Number(body.Rotation.X), Number(body.Rotation.Y), Number(body.Rotation.Z), Number(body.Rotation.W)),
        ["velocity"] = Values(body.Velocity), ["spin"] = Values(body.Spin),
        ["boundsMin"] = Values(body.BoundsMin), ["boundsMax"] = Values(body.BoundsMax),
    };

    private static JsonArray Values(Vector3 v) => new(Number(v.X), Number(v.Y), Number(v.Z));

    private static JsonNode? Number(float value) => float.IsFinite(value) ? JsonValue.Create(value) : null;
}
