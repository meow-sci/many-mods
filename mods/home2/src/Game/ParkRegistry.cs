using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>One body that shares a bubble with a drum: how far it is towards being parked, and where it is frozen.</summary>
internal sealed class ParkEntry(VehicleUpdateState body)
{
    public readonly VehicleUpdateState Body = body;
    public RestState Rest = RestState.Awake;

    /// <summary>For <see cref="RestTest.Energy"/>.</summary>
    public readonly double Arm = BallRolling.ArmOf(body.ReadOnlyVehicle);

    /// <summary>The body's centre and attitude in the drum vehicle's body frame, taken when it parked.</summary>
    public double3 Offset;
    public doubleQuat Body2Drum = doubleQuat.Identity;

    /// <summary>The drum vehicle's mass then. Another mass means another centre, and the offset no longer holds.</summary>
    public float DrumMass;

    /// <summary>The drum's centre from its craft's centre of mass, and how many parts that craft had: what the offset was measured with.</summary>
    public double3 DrumCentre;
    public int DrumParts;

    /// <summary>A sled on its way: put where its path says, whatever touches it.</summary>
    public bool IsHeld;

    /// <summary>For throwing out entries of bodies that left the bubble.</summary>
    public long Tick;

    /// <summary>Of this sub-step, against the drum's material: rest energy and speed.</summary>
    public double Energy, Slip;

    /// <summary>Its centre of mass in the drum's frame, of the last step.</summary>
    public Vec3 InDrum;

    public bool IsParked => Rest.Phase == ParkPhase.Parked;
}

/// <summary>The park state of one bubble. Touched only by the thread that solves the bubble.</summary>
internal sealed class BubblePark
{
    public VehicleUpdateState? Drum;
    public DrumInfo? Info;
    public readonly Dictionary<VehicleUpdateState, ParkEntry> Entries = [];
    public readonly List<ParkEntry> Parked = [];
    public readonly List<VehicleUpdateState> Leaving = [];
    public long Tick;
    public int UnparkSeen;

    /// <summary>The time that the bodies' states are of, s.</summary>
    public double Now;
}

/// <summary>What the worker last knew about a body, for the main thread.</summary>
internal sealed record ParkView(ParkPhase Phase, ParkReason Reason, double Since, double Energy, int Parks, ParkReason LastUnpark);

/// <summary>
/// The park states of all bubbles, the settings the main thread hands to the workers and the views they hand back.
/// </summary>
internal static class ParkRegistry
{
    private static readonly ConditionalWeakTable<PhysicsBubble, BubblePark> Bubbles = [];
    private static readonly ConcurrentDictionary<Vehicle, ParkView> Views = new();
    private static readonly ConcurrentDictionary<Vehicle, byte> UnparkRequests = new();
    private static RestSettingsBox _settings = new(RestSettings.Default);
    private static int _unparkAll;

    private sealed record RestSettingsBox(RestSettings Value);

    /// <summary>Freeze bodies at rest to the drum. Off: the game's own physics alone.</summary>
    public static volatile bool ParkingEnabled = true;

    /// <summary>Use the true distance to the drum's walls instead of bounding spheres for bodies that are not parked.</summary>
    public static volatile bool FreeFlightEnabled = true;

    /// <summary>The drum's floor is ground to a kitten.</summary>
    public static volatile bool WalkingEnabled = true;

    public static RestSettings Settings
    {
        get => Volatile.Read(ref _settings).Value;
        set => Volatile.Write(ref _settings, new RestSettingsBox(value));
    }

    public static BubblePark? Get(PhysicsBubble bubble) => Bubbles.TryGetValue(bubble, out BubblePark? park) ? park : null;

    public static BubblePark GetOrAdd(PhysicsBubble bubble) => Bubbles.GetValue(bubble, static _ => new BubblePark());

    public static void Forget(PhysicsBubble bubble) => Bubbles.Remove(bubble);

    // ---- main thread --------------------------------------------------------------------------------

    public static ParkView? View(Vehicle vehicle) => Views.TryGetValue(vehicle, out ParkView? view) ? view : null;

    public static void RequestUnpark(Vehicle? vehicle)
    {
        if (vehicle == null) Interlocked.Increment(ref _unparkAll);
        else UnparkRequests[vehicle] = 0;
    }

    public static void PruneViews()
    {
        foreach (Vehicle vehicle in Views.Keys)
            if (vehicle.IsDisposed) Views.TryRemove(vehicle, out _);
        foreach (Vehicle vehicle in UnparkRequests.Keys)
            if (vehicle.IsDisposed) UnparkRequests.TryRemove(vehicle, out _);
    }

    public static void ClearViews()
    {
        Views.Clear();
        UnparkRequests.Clear();
    }

    // ---- worker -------------------------------------------------------------------------------------

    public static int UnparkAllCount => Volatile.Read(ref _unparkAll);

    public static bool TakeUnpark(Vehicle vehicle) => !UnparkRequests.IsEmpty && UnparkRequests.TryRemove(vehicle, out _);

    public static void Publish(VehicleUpdateState body, in RestState before, in RestState now, double energy)
    {
        ParkView? old = View(body.ReadOnlyVehicle);
        int parks = old?.Parks ?? 0;
        ParkReason last = old?.LastUnpark ?? ParkReason.None;
        if (now.Phase == ParkPhase.Parked && before.Phase != ParkPhase.Parked) parks++;
        if (now.Phase != ParkPhase.Parked && before.Phase == ParkPhase.Parked) last = now.Reason;
        Views[body.ReadOnlyVehicle] = new ParkView(now.Phase, now.Reason, now.Since, energy, parks, last);
    }

    public static void Unpublish(VehicleUpdateState body) => Views.TryRemove(body.ReadOnlyVehicle, out _);
}
