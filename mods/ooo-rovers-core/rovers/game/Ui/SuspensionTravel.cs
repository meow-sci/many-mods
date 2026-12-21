using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Vertical wheel hub travel relative to the chassis, ignoring steering and tire deflection.</summary>
internal static class SuspensionTravel
{
    internal readonly record struct Range(float Droop, float Bump)
    {
        public bool Available => Bump - Droop > .0001f;
        public float Fraction(float height) => Available ? Math.Clamp((height - Droop) / (Bump - Droop), 0, 1) : float.NaN;
    }

    public static Range[] Build(RoverRig rig)
    {
        var result = new Range[rig.WheelCount];
        var coordinates = new int[RoverRig.MaxDepth];
        var q = new float[rig.Coords.Length];
        for (int i = 0; i < result.Length; i++)
        {
            int count = 0;
            for (int j = rig.Wheels[i].Joint; j >= 0; j = rig.Joints[j].Parent)
            {
                int c = rig.Joints[j].Coord;
                if (c >= 0 && !rig.Coords[c].Locked && !coordinates.AsSpan(0, count).Contains(c))
                    coordinates[count++] = c;
            }
            float low = rig.Wheels[i].Hub.X, high = low;
            Sample(rig, i, coordinates.AsSpan(0, count), q, ref low, ref high);
            result[i] = new Range(low, high);
            Array.Clear(q);
        }
        return result;
    }

    private static void Sample(RoverRig rig, int wheel, ReadOnlySpan<int> coords, Span<float> q, ref float low, ref float high)
    {
        if (coords.IsEmpty)
        {
            float height = Height(rig, wheel, q);
            low = MathF.Min(low, height);
            high = MathF.Max(high, height);
            return;
        }
        int coordinate = coords[0];
        var spec = rig.Coords[coordinate];
        // A rocker-bogie wheel can travel through more than one linked hinge. Sample their limits and
        // interior poses once per rig, including the zero pose, to capture the vertical extrema.
        const int steps = 8;
        for (int sample = 0; sample <= steps; sample++)
        {
            q[coordinate] = spec.Min + (spec.Max - spec.Min) * sample / steps;
            Sample(rig, wheel, coords[1..], q, ref low, ref high);
        }
    }

    public static float Height(RoverRig rig, int wheel, ReadOnlySpan<float> q)
    {
        Vector3 hub = rig.Wheels[wheel].Hub;
        for (int j = rig.Wheels[wheel].Joint; j >= 0; j = rig.Joints[j].Parent)
        {
            var joint = rig.Joints[j];
            if (joint.Coord < 0 || rig.Coords[joint.Coord].Locked) continue;
            Quaternion turn = Quaternion.CreateFromAxisAngle(joint.Axis, joint.Factor * q[joint.Coord]);
            hub = joint.Pivot + Vector3.Transform(hub - joint.Pivot, turn);
        }
        return hub.X;
    }
}
