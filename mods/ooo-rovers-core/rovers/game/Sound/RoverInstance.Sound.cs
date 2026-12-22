using System.Numerics;
using BepuPhysics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

internal sealed partial class RoverInstance
{
    // Written by the step's worker, taken on the main thread while the workers are idle (RoverSound.Collect).
    private SoundTap _tap;
    // The velocity this step would end with if nothing but the wheels touched the craft.
    private BodyVelocity _untouched;

    /// <summary>What the main thread gives the sounds of this frame, and when the rover was last stepped.</summary>
    internal readonly RoverVoiceInput Voice = new();

    // Worker thread, after a solved step: allocates nothing and cannot throw.
    private void HearWheels(Rigged rigged, StepReport report, float gravity, float dt, in BodyVelocity untouched)
    {
        _untouched = untouched;
        _tap.Craft(rigged.Rig.TotalMass, gravity);
        ContactListener listener = rigged.Listener;
        WheelReport[] wheels = report.Wheels;
        float share = rigged.Rig.TotalMass / Math.Max(1, wheels.Length);
        float hardest = 0;
        int at = -1;
        for (int i = 0; i < wheels.Length; i++)
        {
            float hit = listener.Wheel(i, wheels[i].Load, share, dt);
            if (hit > hardest) (hardest, at) = (hit, i);
        }
        listener.WheelsDone();
        if (at >= 0 && hardest > _tap.WheelHit)
            _tap.Wheel(hardest, Vector3.Transform(wheels[at].ContactPoint, Quaternion.Conjugate(_pose.Orientation)));
    }

    // Worker thread, after the game's own contact step: what its velocity differs by came from the chassis touching something.
    private void HearChassis(Rigged rigged, in MotionState motion, bool ground)
    {
        float dt = _stepDt;
        Vector3 change = motion.Velocity.Linear - _untouched.Linear;
        float hit = rigged.Listener.Chassis(change, _tap.Gravity, dt);
        float drag = ground ? ContactListener.Drag(motion.Velocity.Linear, change, _tap.Gravity, dt) : 0;
        if (hit <= _tap.ChassisHit && drag <= _tap.Scrape) return;
        Vector3 place = Vector3.Transform(ContactListener.PlaceOf(change, motion.Velocity.Angular - _untouched.Angular, _reachOfBody),
            Quaternion.Conjugate(motion.Pose.Orientation));
        _tap.Chassis(hit, place);
        _tap.Drag(drag, place);
    }

    /// <summary>Copies what this frame's sounds need out of the last step. Main thread, workers idle; allocates nothing.</summary>
    internal void CollectSound(float realSeconds)
    {
        RoverVoiceInput voice = Voice;
        SoundTap tap = _tap.Take();
        voice.Age = Steps == voice.Step ? voice.Age + realSeconds : 0;
        voice.Step = Steps;
        voice.Tap = default;
        bool stale = voice.Age > RoverVoiceInput.StaleSeconds;
        if (stale) _rigged?.Listener.Reset();
        if (stale || ProbeOffsetCcf != default || ProbeVelocityCcf != null || Recovery.AwaitingPlayer)
        {
            voice.Left = voice.Right = default;
            return;
        }
        // Hits do not wait for a rig: the one that broke a wheel off has just taken the rig with it.
        if (tap.Mass > 0) (voice.Tap, voice.Mass, voice.Gravity) = (tap, tap.Mass, tap.Gravity);
        MotorSide left = voice.Left, right = voice.Right;
        voice.Left = voice.Right = default;
        if (Rig is not { } rig || !CanSolve || Latest is not { Solved: true } shown) return;
        if (shown.Step != Steps)
        {
            // High in a jump nothing is solved: the wheels spin on, unloaded.
            if (NearGround) return;
            left.Load = right.Load = 0;
            (voice.Left, voice.Right) = (left, right);
            return;
        }
        Quaternion toBody = Quaternion.Conjugate(_pose.Orientation);
        for (int i = 0; i < rig.WheelCount; i++)
        {
            ref readonly WheelMount mount = ref rig.Wheels[i];
            if (mount.Motor is not { } motor) continue;
            ref readonly WheelReport wheel = ref shown.Wheels[i];
            float load = MathF.Abs(wheel.MotorTorque) / motor.StallTorque;
            float hz = SoundMix.Hz(motor, shown.SpinRate[i]);
            if (!float.IsFinite(load + hz)) continue;
            (mount.Hub.Y >= 0 ? ref voice.Left : ref voice.Right).Add(hz, load, Vector3.Transform(wheel.Hub, toBody));
        }
        voice.Left.Close();
        voice.Right.Close();
    }
}

/// <summary>The motors on one side of a rover, as one sound source.</summary>
internal struct MotorSide
{
    public float Hz, Load;
    public Vector3 At;
    public int Motors;

    public void Add(float hz, float load, Vector3 at)
    {
        Hz += hz;
        Load += load;
        At += at;
        Motors++;
    }

    public void Close()
    {
        if (Motors < 2) return;
        Hz /= Motors;
        Load /= Motors;
        At /= Motors;
    }
}

/// <summary>One rover's sound for one frame, copied while the workers were idle: the sounds are placed later in the frame,
/// when the next step may already run.</summary>
internal sealed class RoverVoiceInput
{
    /// <summary>A rover no step has touched for this long, real seconds, is at rest on rails: silent.</summary>
    public const float StaleSeconds = 0.25f;

    public long Step = -1;
    public float Age, Gravity, Mass;
    public MotorSide Left, Right;
    public SoundTap Tap;
    public HitGate WheelGate, ChassisGate;
    /// <summary>Dragging, smoothed over the bursts it comes in, and where.</summary>
    public float Drag;
    public Vector3 DragAt;
    /// <summary>Real seconds since the rover last had a running sound to make.</summary>
    public float Quiet = 1;

    public void Listen(float dt)
    {
        // Rise at once, sink slowly.
        if (Tap.Scrape > 0) DragAt = Drag > .1f ? Vector3.Lerp(DragAt, Tap.ScrapeAt, .2f) : Tap.ScrapeAt;
        Drag = Tap.Scrape > Drag ? Tap.Scrape : SoundMix.Toward(Drag, Tap.Scrape, dt, .15f);
        Quiet = SoundMix.ScrapeGain(Drag) > 0 || Audible(Left) || Audible(Right) ? 0 : Quiet + dt;
    }

    private static bool Audible(in MotorSide side) => side.Motors > 0 && SoundMix.Motor(side.Hz, side.Load) > .01f;

    /// <summary>Drops what was heard while the sounds were off.</summary>
    public void Forget()
    {
        Tap = default;
        Left = Right = default;
        WheelGate = ChassisGate = default;
        Drag = 0;
        Quiet = 1;
    }
}
