using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSA;
using MeowSci.FloatyMcFloatface.Core;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// Swaps a vessel's stock Mk1 Command Pod for a Floaty pod, or back, in flight, keeping its crew in their seats.
/// </summary>
/// <remarks>
/// <para>KSA cannot change what a part is once it is built (its modules, sub-parts and colliders all come from its
/// template), so this rebuilds the whole vessel the way loading a save does: <c>Vehicle.SerializeSave</c>, the pod's
/// and its interior's <c>InstanceOf</c> rewritten, the old vessel removed with <c>CrewDisposition.Boarded</c> (the
/// roster is left alone: no mission ends, nobody is killed) and <c>Vehicle.CreateVehicleFromSaveGameData</c> under
/// the same id. Each seat saves its kitten by name and the Floaty interior is the stock one, so the kittens come back
/// in the same seats. The pod's own sub-parts (the window covers the Floaty pod leaves out) start from their template:
/// their saved state is matched by position, which the swap shifts.</para>
/// <para>Only in flight (<see cref="Situation.Freefall"/> on rails, or <see cref="Situation.Maneuvering"/> off them)
/// with the main engines not firing: not on the ground or water. It runs
/// in a prefix on <c>Universe.ExecuteNextVehicleSolvers</c>, where the game's own new vessels appear
/// (<see cref="IndicatorSpawner"/> uses the same point). If the new vessel cannot be built, the old one is built
/// again from its unchanged save.</para>
/// </remarks>
internal sealed class PodSwapper
{
    private static readonly FieldInfo? ManualInputs =
        typeof(Vehicle).GetField("_manualControlInputs", BindingFlags.Instance | BindingFlags.NonPublic);

    private static MethodInfo? _target;
    private static PodSwapper? _instance;
    private static bool _faultLogged;

    private Vehicle? _request;

    public enum PodKind { None, Stock, Floaty }

    /// <summary>Whether the prefix is in.</summary>
    public static bool IsAvailable => _instance != null;

    /// <summary>The last swap's outcome, for the window and the harness.</summary>
    public string Status { get; private set; } = "";

    public bool StatusIsError { get; private set; }

    /// <summary>When <see cref="Status"/> was last set (<see cref="Environment.TickCount64"/>).</summary>
    public long StatusTicks { get; private set; }

    /// <summary>The id of the vessel <see cref="Status"/> is about (the window shows it only for that one).</summary>
    public string StatusVehicle { get; private set; } = "";

    /// <summary>Whether a swap waits for the next physics step.</summary>
    public bool Pending => _request != null;

    /// <summary>Swaps done since the game started (for the harness).</summary>
    public int SwapCount { get; private set; }

    /// <summary>The vessel the last swap built, or null.</summary>
    public Vehicle? LastBuilt { get; private set; }

    public void Apply(Harmony harmony)
    {
        _target = AccessTools.Method(typeof(Universe), nameof(Universe.ExecuteNextVehicleSolvers))
                  ?? throw new MissingMethodException("KSA.Universe.ExecuteNextVehicleSolvers not found");
        harmony.Patch(_target, prefix: new HarmonyMethod(typeof(PodSwapper), nameof(BeforeVehicleSolvers)));
        _instance = this;
    }

    public void Remove(Harmony harmony)
    {
        if (_target != null)
            harmony.Unpatch(_target, AccessTools.Method(typeof(PodSwapper), nameof(BeforeVehicleSolvers)));
        _target = null;
        _instance = null;
        _request = null;
    }

    /// <summary>Which pod a vessel carries: a Floaty pod, a stock Mk1 Command Pod, or neither.</summary>
    public static PodKind KindOf(Vehicle? vehicle)
    {
        if (vehicle is not { IsDisposed: false } || vehicle is KittenEva)
            return PodKind.None;
        var stock = false;
        var parts = vehicle.Parts.Parts;
        for (int i = 0; i < parts.Length; i++)
        {
            var id = parts[i].Template.Id;
            if (string.Equals(id, CabinLayout.PodPartId, StringComparison.Ordinal))
                return PodKind.Floaty;
            if (string.Equals(id, CabinLayout.StockPodPartId, StringComparison.Ordinal))
                stock = true;
        }
        return stock ? PodKind.Stock : PodKind.None;
    }

    /// <summary>Whether <paramref name="vehicle"/> can be swapped now; <paramref name="reason"/> says why not.</summary>
    public static bool CanSwap(Vehicle? vehicle, out string reason)
    {
        reason = "";
        if (!IsAvailable)
            reason = "The pod swap is unavailable (see the log).";
        else if (Program.Editor != null)
            reason = "Swap pods in flight.";
        else if (vehicle is not { IsDisposed: false })
            reason = "No vessel.";
        else if (KindOf(vehicle) == PodKind.None)
            reason = $"{vehicle.Id} has no Mk1 Command Pod.";
        else if (vehicle.Situation is not (Situation.Freefall or Situation.Maneuvering))
            reason = $"Only in flight: it is {Describe(vehicle.Situation)}.";
        else if (EngineFiring(vehicle))
            reason = "Coast first: the engines are firing.";
        else if (Pods.Template(CabinLayout.PodPartId) == null || Pods.Template(CabinLayout.InteriorPartId) == null)
            reason = "The Floaty pod did not load (see the log).";
        return reason.Length == 0;
    }

    /// <summary>Queues swapping <paramref name="vehicle"/>'s pod (stock to Floaty, Floaty to stock) at the next physics
    /// step. False, with <see cref="Status"/> saying why, when it cannot.</summary>
    public bool Request(Vehicle? vehicle)
    {
        StatusVehicle = vehicle?.Id ?? "";
        if (!CanSwap(vehicle, out var reason))
        {
            SetStatus(reason, true);
            return false;
        }
        _request = vehicle;
        SetStatus($"Swapping {vehicle!.Id}'s pod...", false);
        return true;
    }

    private static void BeforeVehicleSolvers()
    {
        var swapper = _instance;
        if (swapper?._request is not { } vehicle)
            return;
        swapper._request = null;
        try
        {
            swapper.Swap(vehicle);
        }
        catch (Exception ex)
        {
            swapper.SetStatus("Failed: " + ex.Message, true);
            if (_faultLogged)
                return;
            _faultLogged = true;
            Console.WriteLine($"floaty-mcfloatface: pod swap failed (logged once): {ex}");
        }
    }

    private void Swap(Vehicle vehicle)
    {
        if (!CanSwap(vehicle, out var reason))
        {
            SetStatus(reason, true);
            return;
        }
        var toFloaty = KindOf(vehicle) == PodKind.Stock;
        var (fromPod, toPod, fromInterior, toInterior) = toFloaty
            ? (CabinLayout.StockPodPartId, CabinLayout.PodPartId, CabinLayout.StockInteriorPartId, CabinLayout.InteriorPartId)
            : (CabinLayout.PodPartId, CabinLayout.StockPodPartId, CabinLayout.InteriorPartId, CabinLayout.StockInteriorPartId);

        // Two copies: the one to build, and the unchanged one to rebuild from if that fails.
        var changed = vehicle.SerializeSave();
        var original = vehicle.SerializeSave();
        var swapped = Rewrite(changed.RootPartInstance, fromPod, toPod, fromInterior, toInterior);
        if (swapped == 0)
        {
            SetStatus($"{vehicle.Id} has no pod to swap.", true);
            return;
        }

        // A stock pod's hull is one solid collider: anything floating in the cabin would start inside it.
        var cleared = toFloaty ? 0 : ClearLoose(vehicle);

        var system = vehicle.System;
        var parent = vehicle.Parent;
        var controlled = ReferenceEquals(Program.ControlledVehicle, vehicle);
        var main = Program.MainViewport;
        var baseFollowed = ReferenceEquals(main.BaseCamera.Following, vehicle);
        var mapFollowed = ReferenceEquals(main.MapCamera.Following, vehicle);
        var mode = main.Mode;

        Universe.DestroyVehicle(vehicle, CrewDisposition.Boarded);
        Vehicle built;
        string? failure = null;
        try
        {
            built = Vehicle.CreateVehicleFromSaveGameData(system, changed);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"floaty-mcfloatface: building the swapped {original.Id} failed, rebuilding it as it was: {ex}");
            failure = ex.Message;
            built = Vehicle.CreateVehicleFromSaveGameData(system, original);
        }
        parent.Children.Add(built);
        LastBuilt = built;

        if (controlled)
            Program.ControlledVehicle = built;
        if (mapFollowed)
            main.MapCamera.SetFollow(built, tidalLocking: false, changeControl: false, alert: false);
        if (baseFollowed)
        {
            main.BaseCamera.SetFollow(built, tidalLocking: false, changeControl: controlled, alert: false);
            if (mode == CameraMode.IVA && main.Mode != CameraMode.IVA)
                main.SetCameraMode(CameraMode.IVA);
        }

        if (failure != null)
        {
            SetStatus($"Could not swap {built.Id}'s pod: {failure}", true);
            return;
        }
        SwapCount++;
        var what = toFloaty ? "a Floaty pod" : "a stock Mk1 pod";
        SetStatus(cleared > 0 ? $"{built.Id} now has {what} ({cleared} loose indicator(s) cleared)." : $"{built.Id} now has {what}.", false);
    }

    /// <summary>Rewrites every <paramref name="fromPod"/> in the tree to <paramref name="toPod"/>, its interior child
    /// from <paramref name="fromInterior"/> to <paramref name="toInterior"/>, and drops the pod's saved sub-parts.
    /// Returns how many pods it changed.</summary>
    private static int Rewrite(PartInstance? part, string fromPod, string toPod, string fromInterior, string toInterior)
    {
        if (part == null)
            return 0;
        var count = 0;
        if (string.Equals(part.InstanceOf, fromPod, StringComparison.Ordinal))
        {
            part.InstanceOf = toPod;
            part.SubPartInstances = null;
            count++;
            if (part.Children != null)
            {
                foreach (var child in part.Children)
                {
                    if (string.Equals(child.InstanceOf, fromInterior, StringComparison.Ordinal))
                        child.InstanceOf = toInterior;
                }
            }
        }
        if (part.Children != null)
        {
            foreach (var child in part.Children)
                count += Rewrite(child, fromPod, toPod, fromInterior, toInterior);
        }
        return count;
    }

    private static int ClearLoose(Vehicle pod)
    {
        var pods = new List<Vehicle>();
        var loose = new List<Vehicle>();
        Pods.Collect(pods, loose);
        var removed = 0;
        foreach (var item in loose)
        {
            if (item.IsDisposed || !ReferenceEquals(Pods.NearestPod(item, pods, IndicatorSpawner.PodReach), pod))
                continue;
            Universe.DestroyVehicle(item);
            removed++;
        }
        return removed;
    }

    /// <summary>Whether the player has the main engines on with the throttle open.</summary>
    private static bool EngineFiring(Vehicle vehicle) =>
        ManualInputs?.GetValue(vehicle) is ManualControlInputs inputs && inputs.EngineOn && vehicle.GetManualThrottle() > 0f;

    private static string Describe(Situation situation) => situation switch
    {
        Situation.Landed or Situation.Rolling or Situation.Dragging or Situation.Bottomed => "on the ground",
        Situation.Floating or Situation.Sailing => "on water",
        _ => situation.ToString().ToLowerInvariant(),
    };

    private void SetStatus(string text, bool error)
    {
        Status = text;
        StatusIsError = error;
        StatusTicks = Environment.TickCount64;
    }
}
