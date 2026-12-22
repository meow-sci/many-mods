using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// How loud and how high rovers sound (docs/rovers/sounds.md). Pure functions of physics values, no game types. A motor's
/// note follows its wheel's speed against the motor's rated speed, so any motor part of any pack has a voice from its own data.
/// </summary>
internal static class SoundMix
{
    /// <summary>The notes the two motor loops were made at, Hz (tools/make-sounds.py).</summary>
    public const float LowLoopHz = 120, HighLoopHz = 480;

    /// <summary>Note of the Moon Buggy's motor at its rated top speed, Hz, and its stall torque, N m.</summary>
    public const float TopHz = 620, ReferenceTorque = 160;

    public const float MotorRange = 100, HitRange = 160;

    /// <summary>The note at rated top speed: bigger motors run lower.</summary>
    public static float Top(float stallTorque) =>
        TopHz * Math.Clamp(MathF.Pow(ReferenceTorque / MathF.Max(stallTorque, 1), 0.13f), 0.7f, 1.45f);

    /// <summary>The note at a wheel spin, rad/s; an overdriven motor goes above its rated note, up to 1.7 times.</summary>
    public static float Hz(MotorSpec rated, float spin) =>
        Top(rated.StallTorque) * Math.Clamp(MathF.Abs(spin) / MathF.Max(rated.NoLoadSpeed, 0.1f), 0, 1.7f);

    /// <summary>Gain of a motor: quiet rolling free, full under load at speed; a stalled motor under torque hums.</summary>
    public static float Motor(float hz, float load)
    {
        load = Math.Clamp(load, 0, 1);
        float turning = Smooth(6, 45, hz);
        float fast = Math.Clamp(hz / TopHz, 0, 1);
        return turning * (0.3f + 0.7f * MathF.Sqrt(load)) * (0.45f + 0.55f * fast) + (1 - turning) * 0.22f * load;
    }

    /// <summary>Equal-power shares of the low and the high loop at a note.</summary>
    public static (float Low, float High) Blend(float hz)
    {
        float t = Smooth(200, 400, hz) * MathF.PI / 2;
        return (MathF.Cos(t), MathF.Sin(t));
    }

    /// <summary>Pitch that brings a loop recorded at <paramref name="note"/> to a note. The limits are on the note heard, so they
    /// are the same for every loop.</summary>
    public static float LowPitch(float hz, float note = LowLoopHz) => Math.Clamp(hz / LowLoopHz, 0.3f, 3.4f) * LowLoopHz / note;
    public static float HighPitch(float hz, float note = HighLoopHz) => Math.Clamp(hz / HighLoopHz, 0.35f, 2.4f) * HighLoopHz / note;

    /// <summary>Whether the numbers a part gives its sound (making-parts.md, "Sounds") can be played; not a number: not given.</summary>
    public static bool PartVolume(float volume) => volume is >= 0 and <= 2;
    public static bool PartNote(float hz) => float.IsNaN(hz) || hz is >= 20 and <= 5000;

    /// <summary>A wheel's hit as a level 0 to 1. Rovers are sprung for their world, so light worlds have gentler hits: the
    /// scale follows gravity part of the way. Measured on the Moon Buggy: full at a 1.5 m drop on Earth.</summary>
    public static float WheelLevel(float hit, float gravity)
    {
        float from = 2 + 0.4f * Math.Clamp(gravity, 0, 20);
        return Math.Clamp((hit - from) / (14 * from), 0, 1);
    }

    /// <summary>A chassis blow as a level 0 to 1; from <see cref="HeavyLevel"/> on it is a crash.</summary>
    public static float ChassisLevel(float hit) => Math.Clamp(MathF.Sqrt(MathF.Max(0, hit - 0.12f) / 5), 0, 1);
    public const float HeavyLevel = 0.55f;

    public static float HitGain(float level) => level <= 0 ? 0 : 0.18f + 0.82f * level;

    public static float ScrapeGain(float drag) => drag < 0.2f ? 0 : Math.Clamp(0.15f + drag / 7, 0, 1);
    public static float ScrapePitch(float drag) => 0.8f + 0.35f * Math.Clamp(drag / 10, 0, 1);

    /// <summary>Light craft knock higher and quieter than heavy ones.</summary>
    public static float WeightPitch(float kg) => Math.Clamp(MathF.Pow(600 / MathF.Max(kg, 1), 0.1f), 0.82f, 1.3f);
    public static float WeightGain(float kg) => Math.Clamp(MathF.Pow(MathF.Max(kg, 1) / 600, 0.18f), 0.4f, 1.15f);

    /// <summary>The game's own fall-off is very slow (made for rockets): on top of it, gone at <paramref name="range"/>.</summary>
    public static float Distance(double metres, float range)
    {
        float d = (float)metres / range;
        return d >= 1 ? 0 : (1 - d * d) / (1 + 16 * d * d);
    }

    /// <summary>
    /// The pressure given to the game's own filter, 1 for clear sound. Thin air muffles; without any air
    /// <paramref name="airless"/> (0 to 1) says how much still comes through the frame and the suit.
    /// </summary>
    public static double Air(double atmospheres, float airless) =>
        Math.Clamp(Math.Max(airless * airless, atmospheres > 0 ? Math.Pow(atmospheres, 0.3) : 0), 0, 1);

    public static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>One frame toward a target with a time constant, seconds.</summary>
    public static float Toward(float value, float target, float dt, float time) =>
        value + (target - value) * (1 - MathF.Exp(-Math.Clamp(dt, 0, 0.25f) / time));
}
