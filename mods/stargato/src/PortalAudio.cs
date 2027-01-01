using Brutal.Numerics;
using KSA;

namespace Stargato;

// The native Sound assets own the samples. KSA retires the one-shots.
internal static class PortalAudio
{
    private static SoundBehavior? _equip, _stow, _open, _transit;
    private static IChannel? _motor;
    internal static string? Problem { get; private set; }
    internal static string? LastCue { get; private set; }
    internal static float LastPitch { get; private set; }

    internal static void Power(bool enabled)
    {
        try
        {
            if (_motor?.IsPlaying() == true) _motor.Stop(stopImmediate: true);
            _motor = enabled
                ? Play(ref _equip, "StargatoEquip", .65f)
                : Play(ref _stow, "StargatoStow", .65f);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    internal static void Open(bool solid)
    {
        try { Play(ref _open, "StargatoOpen", .78f, solid ? 1f : .8f); }
        catch (Exception ex) { Warn(ex.Message); }
    }

    internal static void Transit(in Surface entrance, in Surface exit, double speed)
    {
        try
        {
            // A spectator can be at either end, even on different planets.
            // One stationary emitter avoids doubling the hit or adding Doppler.
            var camera = GameAudio.GetAudioCamera();
            double3 Offset(in Surface s) =>
                s.Gate.Center.Transform(s.Body.GetCcf2Cce()) - s.Body.GetPositionCce(camera);
            var a = Offset(entrance);
            var b = Offset(exit);
            var near = a.LengthSquared() < b.LengthSquared() ? a : b;
            if (!(near.LengthSquared() < 75 * 75)) return;
            Play(ref _transit, "StargatoTransit", .82f, TransitPitch.At(speed),
                new SpatialAudio(near, double3.Zero, 1));
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    private static IChannel? Play(ref SoundBehavior? sound, string id, float gain, float pitch = 1,
        SpatialAudio spatial = default)
    {
        if (sound == null && !ModLibrary.TryGet<SoundBehavior>(id, out sound))
        {
            Warn($"Missing sound {id}");
            return null;
        }
        GameAudio.PlaySound(sound!, spatial, out var channel, gain, startPaused: true);
        if (channel == null) return null;
        channel.PitchMultiplier = pitch;
        channel.UpdatePitch();
        channel.SetPaused(false);
        LastCue = id;
        LastPitch = pitch;
        return channel;
    }

    private static void Warn(string message)
    {
        if (Problem != null) return;
        Problem = message;
        Console.WriteLine($"[stargato] Audio unavailable: {message}");
    }

    internal static void Reset()
    {
        _motor = null;
        _equip = _stow = _open = _transit = null;
        LastCue = Problem = null;
        LastPitch = 0;
    }
}
