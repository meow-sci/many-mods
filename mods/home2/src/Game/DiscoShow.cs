using System;
using System.Diagnostics;
using System.Linq;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The disco: every searchlight that follows nothing wanders and changes its colour (<see cref="DiscoLamp"/>). The same show in every drum.
/// Main thread, once a frame at the simulation point, before <see cref="Spotlights.Frame"/>.
/// </summary>
internal static class DiscoShow
{
    /// <summary>The show goes with the simulation and stands still with it, but no faster than this over real time: time warp makes no strobe.</summary>
    private const double MostHaste = 2.0;

    private static DiscoSettings _settings = DiscoSettings.Default;
    private static DiscoLamp[] _lamps = [];
    private static double _clock, _blends, _simAt;
    private static long _realAt;

    public static bool IsOn { get; private set; }

    public static DiscoSettings Settings => _settings;

    /// <summary>How long it has gone on at its speed, s, and how many colours each light has had on average.</summary>
    public static (double Clock, double Blends) Time => (_clock, _blends);

    public static void Set(bool on, DiscoSettings settings)
    {
        if (Mod.Dims is not { } dims) throw new InvalidOperationException("the mod did not start");
        int heads = Spotlights.HeadsOf(dims).Length;
        settings = settings.Within(heads);
        if (_lamps.Length != heads || settings.Seed != _settings.Seed) _lamps = [.. Enumerable.Range(0, heads).Select(i => new DiscoLamp(settings.Seed, i))];
        if (on && !IsOn) (_realAt, _simAt) = (Stopwatch.GetTimestamp(), Universe.GetElapsedSeconds());
        (IsOn, _settings) = (on, settings);
    }

    public static void Reset()
    {
        (IsOn, _settings, _lamps) = (false, DiscoSettings.Default, []);
        _clock = _blends = 0.0;
    }

    public static void Frame()
    {
        if (!IsOn) return;
        long real = Stopwatch.GetTimestamp();
        double sim = Universe.GetElapsedSeconds(), most = MostHaste * Stopwatch.GetElapsedTime(_realAt, real).TotalSeconds;
        double step = Math.Clamp(sim - _simAt, 0.0, Math.Min(most, 1.0));
        (_realAt, _simAt) = (real, sim);
        // Added up, so that a new speed changes how it goes on and not where it is.
        _clock += _settings.Speed * step;
        _blends += step / _settings.BlendSeconds;
    }

    /// <summary>Where a head looks and in which colour, or null when it does not take part.</summary>
    public static (Vec3 Ahead, Rgb Colour)? Of(SpotlightHead[] heads, int head)
        => IsOn && head < _lamps.Length && _settings.Has(head, heads.Length)
            ? (_lamps[head].Ahead(in heads[head], _clock, _settings.SwingDeg), _lamps[head].Colour(_blends)) : null;
}
