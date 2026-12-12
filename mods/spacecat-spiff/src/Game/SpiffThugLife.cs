using System;
using System.Diagnostics;
using HarmonyLib;
using KSA;
using MeowSci.ThugLife;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// The "Thug Life" toggle: one pair of the shared pixel sunglasses (shared/ThugLife) that slides in from off-screen
/// onto the flown kitten's face and back off again, with unscience's timing and easing. This mod's own copy of the
/// renderer (own Harmony postfix, own GPU objects), so it coexists with unscience's. Not saved: a loaded or
/// re-entered world starts without glasses. Game thread only.
/// </summary>
internal sealed class SpiffThugLife : IDisposable
{
    private readonly ThugLifeRenderManager _manager = new("spacecat-spiff");
    private readonly KittenGlassesToggle _glasses;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastSeconds;
    private object? _system;
    private bool _updateFailed;

    public SpiffThugLife() => _glasses = new KittenGlassesToggle(_manager);

    /// <summary>The running instance, or null before startup, after unload or when its patch failed.</summary>
    public static SpiffThugLife? Instance { get; private set; }

    /// <summary>Installs the render postfix on the mod's Harmony instance. Logs and leaves Thug Life off when the
    /// postfix cannot be installed; the rest of the mod keeps working.</summary>
    public static void Install(Harmony harmony)
    {
        try
        {
            ThugLifeRenderPatches.Apply(harmony);
            Instance = new SpiffThugLife();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"spacecat-spiff: Thug Life unavailable: {ex.Message}");
            try { ThugLifeRenderPatches.Remove(harmony); } catch { }
            Instance = null;
        }
    }

    public static void Uninstall(Harmony harmony)
    {
        try { ThugLifeRenderPatches.Remove(harmony); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: Thug Life unpatch: {ex}"); }
        Instance?.Dispose();
        Instance = null;
    }

    /// <summary>True when the pair is on (or sliding onto) <paramref name="kitten"/>.</summary>
    public bool IsOnFor(Vehicle? kitten) => kitten != null && _glasses.IsOn && ReferenceEquals(_glasses.Wearer, kitten);

    /// <summary>Why the last switch-on failed, or null.</summary>
    public string? LastError => _glasses.LastError;

    /// <summary>The button: slides the pair onto <paramref name="kitten"/>, or off it when it is on.</summary>
    public bool Toggle(KittenEva kitten) => Set(kitten, !IsOnFor(kitten));

    public bool Set(KittenEva kitten, bool on)
    {
        if (!on)
        {
            if (IsOnFor(kitten)) _glasses.TurnOff();
            return true;
        }
        bool ok = _glasses.TurnOn(kitten);
        if (!ok) Console.WriteLine($"spacecat-spiff: Thug Life: {_glasses.LastError}");
        return ok;
    }

    /// <summary>Every frame with real time (slides keep playing when the game is paused or warped): advances the
    /// slides and drops the pair when the world changes.</summary>
    public void Update()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastSeconds, 0, 0.25);
        _lastSeconds = now;
        try
        {
            var system = Universe.CurrentSystem;
            if (!ReferenceEquals(system, _system))
            {
                _glasses.Clear();
                _system = system;
            }
            _manager.Update(dt);
        }
        catch (Exception ex)
        {
            if (!_updateFailed) Console.WriteLine($"spacecat-spiff: Thug Life update: {ex}");
            _updateFailed = true;
        }
    }

    /// <summary>The pair's switch and its renderer, for the harness (<c>spiff.state</c>.thugLife).</summary>
    internal KittenGlassesToggle Glasses => _glasses;

    internal ThugLifeRenderManager Manager => _manager;

    public void Dispose()
    {
        _glasses.Clear();
        _manager.Dispose();
    }
}
