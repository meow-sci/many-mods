using System.Numerics;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

internal sealed partial class RoverInstance
{
    /// <summary>Samples the same copied contact as tire marks, in the sensed physics frame.
    /// No wheel state is modified and no particle is emitted on a solver worker.</summary>
    internal void SampleWheelDust()
    {
        if (Rig is not { } rig || UpdateState is not { } state || state.Origin.Parent is not Celestial body
            || body != RoverDust.CameraBody || !ReferenceEquals(_body, body) || !CanSolve || !NearGround
            || Aloft || Vehicle.Situation.IsOnRails() || ProbeOffsetCcf != default || ProbeVelocityCcf != null || Recovery.AwaitingPlayer
            || Latest is not { Solved: true } snapshot || snapshot.Step != Steps) return;
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;
        doubleQuat toCcf = fixedFrame ? doubleQuat.Identity : body.GetCci2Ccf(state.Origin.Time);
        for (int i = 0; i < rig.WheelCount; i++)
        {
            ref readonly var report = ref snapshot.Wheels[i];
            if (!report.TouchingSoil || report.TouchingRock || !(report.Load > 0) || !float.IsFinite(report.Load)
                || !float.IsFinite(report.Slip) || !float.IsFinite(snapshot.SpinRate[i])) continue;
            float radius = rig.Wheels[i].Wheel.Radius, width = rig.Wheels[i].Wheel.Width;
            Vector3 roll = Vector3.Cross(report.Axle, report.ContactNormal);
            if (!(roll.LengthSquared() > .1f) || !float.IsFinite(roll.LengthSquared())) continue;
            roll = Vector3.Normalize(roll);
            float tread = snapshot.SpinRate[i] * radius, along = Vector3.Dot(snapshot.Velocity, roll);
            float speed = Math.Max(Math.Abs(tread), Math.Abs(along));
            float slipSpeed = Math.Abs(report.Slip) * speed;
            if (!float.IsFinite(slipSpeed) || !(speed > .15f) || !(slipSpeed > .045f)) continue;
            // The solver signs slip according to travel. A powered wheel kicks backward in either drive direction;
            // a braking/locked wheel displaces soil forward. No velocity is inherited from the vessel.
            float directionSign = -Math.Sign(report.Slip) * Math.Sign(Math.Abs(tread) > .05f ? tread : along);
            float height = Patch.Sample(report.ContactPoint, out var n);
            if (!float.IsFinite(height) || !float.IsFinite(n.LengthSquared()) || n.LengthSquared() < .1f) continue;
            Vector3 normal = Vector3.Normalize(n);
            Vector3 kick = roll * directionSign;
            Vector3 across = Vector3.Normalize(Vector3.Cross(normal, kick));
            if (!float.IsFinite(across.LengthSquared())) continue;
            Vec3d contact = ToCcf(state.Origin.PositionBub, _pose.Position + report.ContactPoint - Patch.Up * height, toCcf, fixedFrame);
            double3 point = new(contact.X, contact.Y, contact.Z);
            double3 Native(Vector3 p) { double3 v = new(p.X, p.Y, p.Z); return fixedFrame ? v : v.Transform(toCcf); }
            float activity = Math.Clamp(slipSpeed, 0, 6f);
            float pressure = report.Load / Math.Max(.001f, width * radius * 2);
            float loadScale = Math.Clamp(MathF.Sqrt(pressure / 1200f), .35f, 1.5f);
            float weight = Math.Clamp((activity * 16f + Math.Abs(tread) * .8f) * loadScale, 0, 29f);
            if (weight > .2f) RoverDust.Add(new RoverDust.Sample(point, Native(normal), Native(kick), Native(across), width,
                report.Slip, Math.Abs(tread), along * directionSign, activity, weight));
        }
    }
}
