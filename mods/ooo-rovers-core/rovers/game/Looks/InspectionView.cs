using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>A fixed camera mount in vehicle assembly space. Built once from immutable rest geometry.
/// The wheel and its links move in the picture, never carrying the camera with them.</summary>
internal sealed record InspectionView(int Part, bool Suspension, string Label, Vector3 Eye, Vector3 Forward, Vector3 Up)
{
    internal const float FieldOfView = 55;
    internal const float MaxPitch = 85;

    internal (Vector3 Forward, Vector3 Up) Look(float yaw, float pitch)
    {
        var right = Vector3.Cross(Forward, Up);
        var (s, c) = MathF.SinCos(yaw * (MathF.PI / 180));
        var across = Forward * c + right * s;
        (s, c) = MathF.SinCos(pitch * (MathF.PI / 180));
        return (across * c + Up * s, Up * c - across * s);
    }

    internal static InspectionView[] Build(RoverRig rig, RigLayout layout, Vector3 centre)
    {
        var wheels = WheelOrder(rig);
        var views = new List<InspectionView>();
        int Suspension(int i) => rig.Wheels[i].Joint is int joint && joint >= 0 ? layout.JointParts[joint] : -1;
        int Side(int i) => rig.Wheels[i].Axle.Y < 0 ? -1 : 1;
        var positions = WheelPositions(rig, wheels);

        void Add(int part, bool suspension, string label, Vector3 target, Vector3 offset)
        {
            var forward = -Vector3.Normalize(offset);
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitX));
            var up = Vector3.Cross(right, forward);
            views.Add(new(part, suspension, label, centre + Vector3.Transform(target + offset, layout.Frame),
                Vector3.Transform(forward, layout.Frame), Vector3.Transform(up, layout.Frame)));
        }

        foreach (int i in wheels)
        {
            var wheel = rig.Wheels[i];
            // Three-quarter tread view. Keep the lens above KSA's 0.5 m terrain clamp even for scout wheels.
            float radius = wheel.Wheel.Radius;
            float distance = 2.65f * radius + .5f * wheel.Wheel.Width;
            var offset = new Vector3(MathF.Max(.42f * distance, .56f - radius), Side(i) * .84f * distance,
                positions[i].End * .57f * distance);
            Add(layout.WheelParts[i], false, $"W{i + 1}  {positions[i].Name}", wheel.Hub, offset);
        }

        // A rocker and bogie are two joints on one part. One broadside shot spans all its hubs and pivots.
        foreach (var group in wheels.Where(i => Suspension(i) >= 0).GroupBy(Suspension))
        {
            int i = group.First();
            var wheel = rig.Wheels[i];
            float r = wheel.Wheel.Radius;
            var lo = wheel.Hub;
            var hi = lo;
            int joints = 0;
            for (int j = 0; j < layout.JointParts.Length; j++)
            {
                if (layout.JointParts[j] != group.Key) continue;
                joints++;
                lo = Vector3.Min(lo, rig.Joints[j].Pivot);
                hi = Vector3.Max(hi, rig.Joints[j].Pivot);
            }
            foreach (int k in group)
            {
                lo = Vector3.Min(lo, rig.Wheels[k].Hub);
                hi = Vector3.Max(hi, rig.Wheels[k].Hub);
                r = MathF.Max(r, rig.Wheels[k].Wheel.Radius);
            }

            var target = (lo + hi) * .5f;
            var span = hi - lo;
            if (joints > 1)
            {
                float distance = MathF.Max(span.X + 2 * r, (span.Z + 2 * r) / 1.5f) * 1.2f + span.Y * .5f;
                Add(group.Key, true, Side(i) < 0 ? "Left rocker" : "Right rocker", target,
                    new Vector3(.42f * distance, Side(i) * distance, 0));
            }
            else
            {
                // Look along the chassis from the nearer end, between the tire and the deck, at the moving arm.
                float distance = MathF.Max(span.Length() * .9f, 2.35f * r);
                Add(group.Key, true, positions[i].Name, target, new Vector3(MathF.Max(.64f * distance, .56f - r),
                    .10f * Side(i) * distance, positions[i].End * .88f * distance));
            }
        }
        return [.. views];
    }

    private static int[] WheelOrder(RoverRig rig) => Enumerable.Range(0, rig.WheelCount)
        .OrderByDescending(i => MathF.Round(rig.Wheels[i].Hub.Z, 3)).ThenBy(i => rig.Wheels[i].Hub.Y).ToArray();

    // The camera picker and telemetry use the same names, indexed by the immutable rig wheel index.
    internal static (string Name, int End)[] WheelPositions(RoverRig rig, int[]? wheels = null)
    {
        var positions = new (string, int)[rig.WheelCount];
        foreach (var side in (wheels ?? WheelOrder(rig)).GroupBy(i => rig.Wheels[i].Axle.Y < 0 ? -1 : 1))
        {
            int index = 0, count = side.Count();
            foreach (int i in side)
            {
                string position = count == 1 ? "" : index == 0 ? "Front " : index == count - 1 ? "Rear "
                    : count == 3 ? "Middle " : $"Row {index + 1} ";
                positions[i] = (position + (side.Key < 0 ? "left" : "right"), index < count / 2f ? 1 : -1);
                index++;
            }
        }
        return positions;
    }
}
