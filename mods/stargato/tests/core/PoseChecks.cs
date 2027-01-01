using Brutal.Numerics;
using RenderCore;
using RenderCore.Animation;

namespace Stargato;

internal static class PoseChecks
{
    private static void Near(float3 a, float3 b, string name)
    {
        if (!((a - b).Length() < 1e-4f)) throw new InvalidOperationException($"{name}: {a} and {b} differ.");
    }

    private static void CheckFrame(float4x4 frame, float3 target, float3 grip)
    {
        Near(float3.Normalize(target - frame.Translation), frame.Z.XYZ, "Muzzle axis");
        Near(float3.Cross(frame.X.XYZ, frame.Y.XYZ), frame.Z.XYZ, "Handedness");
        Near(float3.Transform(new float3(0, -9.4f, -23.5f), frame), grip, "Grip centre");
    }

    private static void AimLimits()
    {
        const float deg = MathF.PI / 180;
        var motion = new AimMotion();
        float3 last = float3.UnitZ;
        void Sweep(float3 target, float dt)
        {
            var current = float3.Normalize(motion.Step(target, dt));
            float yaw = MathF.Atan2(current.X, current.Z) / deg;
            float pitch = MathF.Asin(current.Y) / deg;
            float change = MathF.Acos(Math.Clamp(float3.Dot(last, current), -1, 1)) / deg;
            if (!(yaw is >= -55.01f and <= 22.01f && pitch is >= -40.01f and <= 14.01f &&
                change <= 240 * Math.Clamp(dt, 0, .05f) + .05f))
                throw new InvalidOperationException($"Aim limit: {yaw}, {pitch}, step {change}");
            last = current;
        }

        // Deliberately reverse the pointer, cross the rear seam and lose depth.
        foreach (var target in new[] { float3.UnitX, -float3.UnitX, float3.UnitY, -float3.UnitY,
                     -float3.UnitZ, float3.Zero, new float3(float.NaN, 0, 1) })
        {
            Sweep(target, .4f);
            for (int i = 0; i < 60; i++) Sweep(target, 1f / 60);
        }
        for (int i = 0; i < 240; i++) Sweep(new float3(i % 2 == 0 ? 1 : -1, .5f, .1f), 1f / 120);
        var still = motion.Step(float3.UnitX, 0);
        Near(still, motion.Step(-float3.UnitX, 0), "No time elapsed");

        static float3 Track(int fps)
        {
            var smooth = new AimMotion();
            float3 result = default;
            for (int i = 0; i < fps / 4; i++) result = smooth.Step(new float3(.18f, .12f, 1), 1f / fps);
            if (!(result.X > 160 && result.X < 180)) throw new InvalidOperationException("Aim response");
            return result / 1000;
        }
        Near(Track(32), Track(144), "Consistent aim across frame rates");
    }

    internal static void Run()
    {
        AimLimits();
        var random = new Random(6121);
        float Sample() => random.NextSingle() * 2f - 1;
        float3 Direction() => float3.Normalize(new float3(Sample(), Sample(), Sample()));
        float3[] axes = [float3.UnitX, -float3.UnitX, float3.UnitY, -float3.UnitY, float3.UnitZ, -float3.UnitZ];
        var grip = new float3(5.1f, 6.2f, 7.3f);
        for (int i = 0; i < 10_000; i++)
        {
            float3 target = grip + (i < axes.Length ? axes[i] : Direction()) * (30 + random.NextSingle() * 7470);
            CheckFrame(ProjectorPose.Emitter(grip, target), target, grip);
        }

        // A six-bone test rig with the same local * parent composition as KSA.
        using var rig = new Skeleton(6);
        rig.BoneNames = ["Root", "Shoulder_R", "Elbow_R", "Wrist_R", "IndexFinger1_R", "PinkyFinger1_R"];
        for (int i = 0; i < 6; i++) rig.NodeInfo[i].ParentIndex = i == 5 ? 3 : i - 1;
        var pose = new ProjectorPose(rig);
        var world = new float4x4[6];
        for (int i = 0; i < 500; i++)
        {
            float3 target = Direction() * 1000;
            TransformTRS[] local =
            [
                new() { Rotation = floatQuat.CreateFromAxisAngle(float3.UnitZ, Sample() * 3) },
                new() { Translation = new float3(-10, 0, 0) },
                new() { Translation = new float3(-13, 0, 0) },
                new() { Translation = new float3(-15, 0, 0) },
                new() { Translation = new float3(-3, 2, 0) },
                new() { Translation = new float3(-3, -2, 0) }
            ];
            pose.Aim(rig, local, target);
            for (int j = 0; j < 6; j++)
                world[j] = local[j].CreateMatrix() * (j == 0 ? float4x4.Identity : world[rig.NodeInfo[j].ParentIndex]);
            float reach = (world[3].Translation - world[1].Translation).Length();
            if (!(MathF.Abs(reach - 25.2f) < .001f)) throw new InvalidOperationException("Arm reach");
            CheckFrame(pose.Frame(world, target), target, (world[4].Translation + world[5].Translation) * .5f);
        }
        Console.WriteLine("Projector checks passed for 10,000 aim points and 500 arm poses.");
    }
}
