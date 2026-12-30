using System.Numerics;
using MeowSci.SurfaceMarks;

namespace MeowSci.OneSmallStepLib;

// Velocity is the last published surface-relative sample before the solver
// resolves contact. The normal component drives the bowl and the tangent the furrow.
internal struct Impact
{
    private Vector3 _incoming;
    private bool _armed;
    public void Air(Vector3 velocity)
    {
        _incoming = velocity;
        _armed = true;
    }

    public bool Consume(out Vector3 incoming)
    {
        incoming = _incoming;
        bool armed = _armed;
        _armed = false;
        return armed;
    }

    public static Print Shape(in Print surface, Vector3 velocity, float upright, float faceDown, int variant,
        out float downward, out float sideways)
    {
        float normalSpeed = Vector3.Dot(velocity,surface.Normal);
        downward = Math.Max(0,-normalSpeed);
        Vector3 tangent = velocity-surface.Normal*normalSpeed;
        sideways = tangent.Length();
        bool sliding = sideways > 1.15f && sideways > downward*.32f;
        bool facePlant = MathF.Abs(upright) < .80f && faceDown > .50f;
        // One uniform roll selects layout, mirror and wear independently.
        int tile = (sliding ? 16 : facePlant ? 14 : 12) + (variant & 1) + (variant >> 2) * Print.Layouts;
        byte force = (byte)Math.Clamp(48 + 33*downward + 4*sideways, 48, 255);
        byte slip = sliding ? (byte)Math.Clamp((sideways-1)*32, 0, 255)
            : (variant & 2) != 0 ? Print.Mirror : (byte)0;
        var p = surface with { Tile = (sbyte)tile, Force = force, Slip = slip };
        if (!sliding && !facePlant) return p;
        // The visor is ahead of the suit centre. A skid starts at the impact
        // and extends along the direction of travel regardless of attitude.
        Vector3 forward = sliding ? tangent / sideways : p.Forward;
        Vector3 shift = forward * (sliding ? p.Size.Y*.24f : .14f);
        var c = p.Centre;
        return p with { Forward = forward, Centre = new(c.X+shift.X,c.Y+shift.Y,c.Z+shift.Z) };
    }
}

internal static class Impressions
{
    public const int DefaultFullPercent = 70;
    // Choose the class first. Excluding the previous tile within that class preserves the class weights.
    public static int Pick(Random random, int fullPercent, int previous)
    {
        int roll = random.Next(300);
        ReadOnlySpan<byte> tiles = roll < 3*fullPercent ? [1,2,8,10]
            : roll < 200+fullPercent ? [3,5,6,7] : [4,9];
        int skip = tiles.IndexOf((byte)previous);
        if (skip < 0) return tiles[random.Next(tiles.Length)];
        int i = random.Next(tiles.Length-1);
        return tiles[i >= skip ? i+1 : i];
    }
}

// A change in physics jump time survives a one-tick JumpFired pulse between render frames.
// Never arm from an initial spawn, free flight alone or recovery after a tumble.
internal struct Jump
{
    private bool _seen, _armed, _flew;
    private double _time;

    public bool Touchdown(double time, bool fired, bool flight, bool grounded, bool contact, bool upright, double liftoff = 0)
    {
        // On the first pose after a reset we may already be airborne. KSA records
        // both timestamps from the same physics tick only for an actual jump.
        bool firstFlight = !_seen && flight && time > 0 && time == liftoff;
        if (fired || firstFlight || (_seen && time > _time))
        {
            _armed = true;
            _flew = false;
        }
        _time = time;
        _seen = true;
        if (!_armed) return false;
        if (flight)
        {
            _flew = true;
            return false;
        }
        if (grounded && (!_flew || !contact)) return false;
        _armed = false;
        return grounded && upright && contact && _flew;
    }
}

internal struct Foot
{
    private bool _down, _marked;
    private Point _last;

    // Hysteresis between the sole resting flat and rising into the swing.
    public bool Planted(float ankleX, float ankleZ, float toeZ, float toeReach, bool sprint)
    {
        if (ankleX < -.04f) _down = false;
        if (_down || !(ankleX > -.025f && toeReach > .035f && ankleZ >= (sprint ? -.108f : -.100f)
            && toeZ >= (sprint ? -.060f : -.050f))) return false;
        return _down = true;
    }

    public bool Moved(Point point)
    {
        if (_marked && point.RelativeTo(_last).LengthSquared() < .12f*.12f) return false;
        _last = point;
        return _marked = true;
    }
}
