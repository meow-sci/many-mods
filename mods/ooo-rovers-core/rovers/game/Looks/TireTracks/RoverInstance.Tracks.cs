using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;
using MeowSci.SurfaceMarks;

namespace MeowSci.OutOfOptions.Rovers;

internal sealed partial class RoverInstance
{
    private TrackChain[] _trackChains = [];
    private RoverRig? _trackRig;
    private Celestial? _trackBody;
    private int _trackEpoch = -1, _trackResets;
    private long _trackStep = -1;
    internal long TrackSegments { get; private set; }
    internal double TrackMetres { get; private set; }

    internal void ResetTrackMetrics()
    {
        TrackSegments = 0;
        TrackMetres = 0;
    }

    /// <summary>Sample the copied result while the workers are idle. The solver's points are relative to
    /// the pose it sensed, so use that pose from SenseCore rather than the integrated pose of the next step.</summary>
    internal void SampleTireTracks()
    {
        if (Rig is not { } rig || UpdateState is not { } state || state.Origin.Parent is not Celestial body
            || rig.WheelCount == 0 || ContactPolicy.Owner(state.IsKitten, isWheelContact: true) != MarkOwner.Wheels
            || !ReferenceEquals(_body, body) || !CanSolve || !NearGround || Aloft || Vehicle.Situation.IsOnRails()
            || ProbeOffsetCcf != default || ProbeVelocityCcf != null || Recovery.AwaitingPlayer
            || Latest is not { Solved: true } snapshot || snapshot.Step != Steps)
        {
            BreakTracks();
            return;
        }

        int resets = Recovery.ManualResets + Recovery.Recovered;
        if (_trackRig != rig || _trackBody != body || _trackEpoch != TireTracks.Epoch || _trackResets != resets)
        {
            if (_trackChains.Length != rig.WheelCount) _trackChains = new TrackChain[rig.WheelCount];
            BreakTracks();
            _trackRig = rig;
            _trackBody = body;
            _trackEpoch = TireTracks.Epoch;
            _trackResets = resets;
            // Even if the copied snapshot predates a manual reposition, it cannot seed the new chain.
            _trackStep = snapshot.Step;
            return;
        }
        if (snapshot.Step == _trackStep) return;
        long steps = snapshot.Step - _trackStep;
        _trackStep = snapshot.Step;
        if (steps < 1 || steps > 24 || !float.IsFinite(snapshot.Velocity.LengthSquared())
            || !float.IsFinite(snapshot.AngularSpeed))
        {
            BreakTracks();
            return;
        }
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;
        doubleQuat toCcf = fixedFrame ? doubleQuat.Identity : body.GetCci2Ccf(state.Origin.Time);
        // A few batched physics ticks are normal. A jump over more than a few metres between samples isn't a strip.
        double maxGap = Math.Clamp((snapshot.Velocity.Length() + snapshot.AngularSpeed * _reachOfBody) * steps / 40.0
            + 0.65, 1.0, 4.0);
        for (int i = 0; i < _trackChains.Length; i++)
        {
            ref TrackChain chain = ref _trackChains[i];
            ref readonly WheelReport report = ref snapshot.Wheels[i];
            if (!report.TouchingSoil || report.TouchingRock || !(report.Load > 0) || !float.IsFinite(report.Load)
                || !float.IsFinite(report.Slip) || !float.IsFinite(report.Sinkage))
            {
                chain.Break();
                TireTracks.Reject();
                continue;
            }
            float width = rig.Wheels[i].Wheel.Width, radius = rig.Wheels[i].Wheel.Radius;
            var motion = TrackMotion.FromContact(report.Slip, report.TreadSpeed, report.AlongSpeed,
                report.SideSlipSpeed, Math.Clamp(steps * _stepDt, 0, .25f));
            // The pressure-weighted contact is inside deformable soil. Move it to the undisturbed
            // terrain height so even a deeply buried tread marks the visible surface above it.
            float height = Patch.Sample(report.ContactPoint, out var n);
            if (!float.IsFinite(height) || !float.IsFinite(report.ContactNormal.LengthSquared())
                || report.ContactNormal.LengthSquared() < 0.1f)
            {
                chain.Break();
                TireTracks.Reject();
                continue;
            }
            Vec3d point = ToCcf(state.Origin.PositionBub, _pose.Position + report.ContactPoint - Patch.Up * height, toCcf, fixedFrame);
            double3 normal = new(n.X, n.Y, n.Z);
            if (!fixedFrame) normal = normal.Transform(toCcf);
            // Soil compaction deepens with pressure and slip, including a locked/braking wheel.
            float pressure = report.Load / Math.Max(0.001f, width * radius * 2);
            float strength = Math.Clamp(0.25f + 0.25f * MathF.Log10(1 + pressure / 200)
                + Math.Abs(report.Slip) * 0.25f + report.Sinkage / Math.Max(radius, 0.01f), 0.25f, 1);
            Vec3d up = new(normal.X, normal.Y, normal.Z), roll = default;
            if (motion.DigMetres > 0)
            {
                double3 axle = new(report.Axle.X, report.Axle.Y, report.Axle.Z);
                if (!fixedFrame) axle = axle.Transform(toCcf);
                roll = Vec3d.Cross(up, new Vec3d(axle.X, axle.Y, axle.Z));
            }
            if (chain.Sample(point, up, width, strength, motion, maxGap, out TrackStrip strip, roll)
                && TireTracks.Write(body, ref chain, strip))
            {
                if (chain.ReplacedLength == 0) TrackSegments++;
                TrackMetres += strip.Length - chain.ReplacedLength;
            }
        }
    }

    private void BreakTracks()
    {
        for (int i = 0; i < _trackChains.Length; i++) _trackChains[i].Break();
    }
}
