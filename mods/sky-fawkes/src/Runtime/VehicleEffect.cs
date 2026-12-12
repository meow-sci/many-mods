using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using SkyFawkes.Rendering;
using KSA;

namespace SkyFawkes.Runtime;

/// <summary>Per-vehicle state: smoothing, wall temperature, animation phase and its gas. Main thread only.</summary>
internal sealed class VehicleEffect
{
    /// <summary>Low-pass time constant of the flow direction, s (real time).</summary>
    internal const double FlowSmoothingSeconds = 0.1;

    internal VehicleEffect(Vehicle vehicle, double ambientTemperature)
    {
        Vehicle = vehicle;
        Seed = StableSeed(vehicle);
        WallTemperature = double.IsFinite(ambientTemperature) && ambientTemperature > 0.0 ? ambientTemperature : 250.0;
    }

    internal Vehicle Vehicle { get; }

    /// <summary>0..255, from the vehicle's name at creation (FNV-1a), so the noise differs between vehicles.</summary>
    internal int Seed { get; }

    /// <summary>Real time (s, runtime clock) when the vehicle last needed this state.</summary>
    internal double LastSeen;

    /// <summary>Lagged hull temperature, K.</summary>
    internal double WallTemperature;

    /// <summary>Streak phase, wrapped at 32768.</summary>
    internal float Phase;

    /// <summary>Smoothed unit downstream flow direction, assembly axes.</summary>
    internal Vector3 Flow;

    internal bool HasFlow;

    /// <summary>True while the wall temperature comes from the preview rather than from flight.</summary>
    internal bool WasPreview;

    /// <summary>The gas round the vehicle, from its first glow until it has been dark for a while.</summary>
    internal CraftGas? Gas;

    /// <summary>Real time (s, runtime clock) when its plasma was last submitted.</summary>
    internal double LastGlow;

    /// <summary>Moves the smoothed flow toward <paramref name="target"/> (unit) with a 0.1 s time constant.</summary>
    internal void SmoothFlow(Vector3 target, double dtSeconds)
    {
        if (!HasFlow)
        {
            Flow = target;
            HasFlow = true;
            return;
        }

        float blend = dtSeconds > 0.0 ? (float)(1.0 - Math.Exp(-dtSeconds / FlowSmoothingSeconds)) : 0f;
        Vector3 mixed = Flow + (target - Flow) * blend;
        float length = mixed.Length();
        Flow = length > 1e-4f && float.IsFinite(length) ? mixed / length : target;
    }

    internal void AdvancePhase(float scrollRate, double dtSeconds)
    {
        if (!(dtSeconds > 0.0) || !float.IsFinite(scrollRate)) return;
        float phase = Phase + (float)(scrollRate * dtSeconds);
        if (!float.IsFinite(phase)) phase = 0f;
        phase %= 32768f;
        Phase = phase < 0f ? phase + 32768f : phase;
    }

    private static int StableSeed(Vehicle vehicle)
    {
        string? id = vehicle.Id;
        if (string.IsNullOrEmpty(id)) return RuntimeHelpers.GetHashCode(vehicle) & 0xFF;
        uint hash = 2166136261u;
        foreach (char c in id)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return (int)((hash ^ (hash >> 8) ^ (hash >> 16) ^ (hash >> 24)) & 0xFF);
    }
}

/// <summary>Effects by vehicle (weakly keyed) plus a list for sweeping. Lookups do not allocate.</summary>
internal sealed class EffectTable
{
    private readonly ConditionalWeakTable<Vehicle, VehicleEffect> _byVehicle = new();
    private readonly List<VehicleEffect> _all = new(16);

    internal int Count => _all.Count;

    internal VehicleEffect this[int index] => _all[index];

    internal bool TryGet(Vehicle vehicle, [NotNullWhen(true)] out VehicleEffect? effect) =>
        _byVehicle.TryGetValue(vehicle, out effect);

    internal VehicleEffect Create(Vehicle vehicle, double ambientTemperature)
    {
        var effect = new VehicleEffect(vehicle, ambientTemperature);
        _byVehicle.AddOrUpdate(vehicle, effect);
        _all.Add(effect);
        return effect;
    }

    /// <summary>Removes the effect at <paramref name="index"/> by swapping the last one into its place.</summary>
    internal void RemoveAt(int index)
    {
        VehicleEffect effect = _all[index];
        int last = _all.Count - 1;
        _all[index] = _all[last];
        _all.RemoveAt(last);
        _byVehicle.Remove(effect.Vehicle);
    }

    internal void Clear()
    {
        _all.Clear();
        _byVehicle.Clear();
    }
}
