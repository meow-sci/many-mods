using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// What a rover's physics steps give its sounds between two frames: the hardest hit on a wheel and on the chassis, and how
/// hard the chassis drags. The step's worker adds, the main thread takes while the workers are idle. No game types: checked
/// headless. Places are in the vehicle's axes from its centre of mass.
/// </summary>
internal struct SoundTap
{
    /// <summary>Hardest load jump on a wheel over what it carried, m/s² of its share of the craft.</summary>
    public float WheelHit;
    /// <summary>Velocity change the ground or another craft gave the chassis within about 50 ms, m/s.</summary>
    public float ChassisHit;
    /// <summary>Chassis dragging: speed over the ground, m/s, weighed by how hard it presses (0 to 1).</summary>
    public float Scrape;
    public Vector3 WheelAt, ChassisAt, ScrapeAt;
    /// <summary>Part id of the wheel hit hardest: its part says what it sounds like.</summary>
    public string? WheelPart;
    /// <summary>The craft and world the steps ran with, kept with them: a hit can break the craft before it is heard.
    /// No mass: no step was heard.</summary>
    public float Mass, Gravity;

    public void Craft(float mass, float gravity) => (Mass, Gravity) = (mass, gravity);

    public void Wheel(float hit, Vector3 at, string part)
    {
        if (hit > WheelHit) (WheelHit, WheelAt, WheelPart) = (hit, at, part);
    }

    public void Chassis(float hit, Vector3 at)
    {
        if (hit > ChassisHit) (ChassisHit, ChassisAt) = (hit, at);
    }

    public void Drag(float scrape, Vector3 at)
    {
        if (scrape > Scrape) (Scrape, ScrapeAt) = (scrape, at);
    }

    public SoundTap Take()
    {
        SoundTap taken = this;
        this = default;
        return taken;
    }
}

/// <summary>The motors on one side of a rover, as one sound source. Motors of different kinds share the sound of the strongest.</summary>
internal struct MotorSide
{
    public float Hz, Load;
    public Vector3 At;
    public int Motors;
    /// <summary>Part id of the strongest motor, the first of equals.</summary>
    public string? Part;
    private float _torque;

    public void Add(float hz, float load, Vector3 at, string part, float torque)
    {
        Hz += hz;
        Load += load;
        At += at;
        Motors++;
        if (torque > _torque) (_torque, Part) = (torque, part);
    }

    public void Close()
    {
        if (Motors < 2) return;
        Hz /= Motors;
        Load /= Motors;
        At /= Motors;
    }
}

/// <summary>Finds hits in the steps of one rover. Worker thread: a few additions per wheel, no allocation.</summary>
internal sealed class ContactListener(int wheels)
{
    // A wheel's usual load follows within this time: bumps count against it, driving uphill does not.
    private const float LoadMemory = 0.1f;
    // The game's contact spreads one blow over some steps: they add up within this time.
    private const float BlowMemory = 0.05f;

    private readonly float[] _usual = new float[wheels];
    private float _blow;
    private bool _primed;

    /// <summary>The coming steps start from the loads as they are (after a rest on rails).</summary>
    public void Reset()
    {
        _primed = false;
        _blow = 0;
    }

    /// <summary>One wheel after a step: how much more it carries than it did lately, as acceleration of its share, m/s².</summary>
    public float Wheel(int i, float load, float share, float dt)
    {
        if (!float.IsFinite(load) || !(share > 0)) return 0;
        ref float usual = ref _usual[i];
        float jump = _primed ? MathF.Max(0, load - usual) / share : 0;
        usual = _primed ? usual + (load - usual) * (1 - MathF.Exp(-dt / LoadMemory)) : load;
        return jump;
    }

    /// <summary>All wheels of the first step were seen.</summary>
    public void WheelsDone() => _primed = true;

    /// <summary>
    /// The chassis after the game's own contact step: <paramref name="change"/> is its velocity against what it had without
    /// contact. Standing on something costs g dt each step, which is no blow.
    /// </summary>
    public float Chassis(Vector3 change, float gravity, float dt)
    {
        float push = change.Length();
        if (!float.IsFinite(push)) return 0;
        float excess = MathF.Max(0, push - 1.5f * gravity * dt - 0.02f);
        _blow = _blow * MathF.Exp(-dt / BlowMemory) + excess;
        return _blow;
    }

    /// <summary>Speed along the contact weighed by how much of the craft's weight the contact holds (0 to 1).</summary>
    public static float Drag(Vector3 velocity, Vector3 change, float gravity, float dt)
    {
        float push = change.Length();
        if (!(push > 1e-4f) || !float.IsFinite(push)) return 0;
        Vector3 normal = change / push;
        float along = (velocity - normal * Vector3.Dot(velocity, normal)).Length();
        return along * Math.Clamp(push / MathF.Max(gravity * dt, 0.01f), 0, 1);
    }

    /// <summary>
    /// Where a push acted, from the turn it gave: opposite to the push, off to the side by what a body of this size needs
    /// to turn so. An estimate good enough to place a sound on the right corner of the craft.
    /// </summary>
    public static Vector3 PlaceOf(Vector3 change, Vector3 turn, float reach)
    {
        float squared = change.LengthSquared();
        if (!(squared > 1e-8f) || !(reach > 0)) return default;
        float gyration = 0.45f * reach;
        Vector3 side = Vector3.Cross(change, turn) * (gyration * gyration / squared);
        float length = side.Length();
        if (!float.IsFinite(length)) return default;
        if (length > reach) side *= reach / length;
        return side - change * (0.3f * reach / MathF.Sqrt(squared));
    }
}

/// <summary>Turns the level of one kind of hit, frame by frame, into single sounds: waits for the peak of a blow, then lets
/// only a clearly harder one through until it has died away.</summary>
internal struct HitGate
{
    private const float Fade = 0.35f;
    private const int MostFrames = 3;
    private float _heard, _pending;
    private Vector3 _at;
    private int _frames;

    /// <summary>The part of the last peak. It is kept, as the sound comes up to three frames after the blow.</summary>
    public string? Part { get; private set; }

    public bool Next(float level, Vector3 at, float dt, out float hit, out Vector3 place, string? part = null)
    {
        hit = 0;
        place = default;
        _heard *= MathF.Exp(-MathF.Max(dt, 0) / Fade);
        bool grows = level > _pending;
        if (grows) (_pending, _at, Part) = (level, at, part);
        if (_pending <= 0) return false;
        if (grows && ++_frames < MostFrames) return false;
        bool sounds = _pending > 1.3f * _heard + 0.02f;
        if (sounds)
        {
            (hit, place) = (_pending, _at);
        }
        // A level that keeps coming back at the same strength is one long contact, not a row of new blows.
        _heard = MathF.Max(_heard, _pending);
        _pending = 0;
        _frames = 0;
        return sounds;
    }
}
