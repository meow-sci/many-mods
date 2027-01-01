using Brutal.Numerics;
using RenderCore;
using RenderCore.Animation;

namespace Stargato;

// Smooth in the suit frame so a camera cut, a teleport or a very close hit
// cannot swing the wrist through the helmet. +X is the kitten's left.
internal struct AimMotion
{
    private const float Rad = MathF.PI / 180f;
    private float _yaw, _pitch;

    internal float3 Step(float3 target, float seconds)
    {
        float yaw = 0, pitch = -7 * Rad;
        float length2 = target.LengthSquared();
        if (length2 > 1e-6f && float.IsFinite(length2))
        {
            var ray = target / MathF.Sqrt(length2);
            // Reduce steering behind the shoulder instead of wrapping at +/-180.
            float front = Math.Clamp(1 + ray.Z, 0, 1);
            yaw = Math.Clamp(MathF.Atan2(ray.X, MathF.Max(.35f, ray.Z)), -55 * Rad, 22 * Rad) * front;
            pitch = Math.Clamp(MathF.Asin(Math.Clamp(ray.Y, -1, 1)), -40 * Rad, 14 * Rad);
        }

        // A time-based lerp for fine aiming and a maximum joint slew for flicks.
        float dt = float.IsFinite(seconds) ? Math.Clamp(seconds, 0, .05f) : 0;
        float dx = yaw - _yaw, dy = pitch - _pitch;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        float blend = 1 - MathF.Exp(-dt / .075f);
        if (distance > 0) blend = MathF.Min(blend, 240 * Rad * dt / distance);
        _yaw += dx * blend;
        _pitch += dy * blend;
        var (x, z) = MathF.SinCos(_yaw);
        var (y, horizontal) = MathF.SinCos(_pitch);
        // Use a fixed visual range. Only Sight and SurfacePick own the shot ray.
        return new float3(x * horizontal, y, z * horizontal) * 1000;
    }
}

/// <summary>Right arm only. Model space is centimetres, +X left, +Y up, +Z forward.</summary>
internal sealed class ProjectorPose
{
    private readonly int _shoulder, _elbow, _wrist, _index, _pinky;
    private readonly int[] _fingers;
    private static readonly floatQuat Curl = floatQuat.CreateFromAxisAngle(float3.UnitY, .18f);

    internal ProjectorPose(Skeleton skeleton)
    {
        var names = skeleton.BoneNames ?? throw new InvalidOperationException("Unnamed kitten skeleton.");
        int Bone(string name)
        {
            for (int i = 0; i < names.Count; i++)
                if (names[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        _shoulder = Bone("Shoulder_R");
        _elbow = Bone("Elbow_R");
        _wrist = Bone("Wrist_R");
        if (_shoulder < 0 || _elbow < 0 || _wrist < 0)
            throw new InvalidOperationException("Missing Shoulder_R, Elbow_R or Wrist_R.");
        int Finger(string name)
        {
            for (int i = 0; i < names.Count; i++)
                if (skeleton.NodeInfo[i].ParentIndex == _wrist &&
                    names[i].Contains(name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        _index = Finger("index");
        _pinky = Finger("pinky");
        if (_pinky < 0) _pinky = Finger("little");
        Span<int> fingers = [_index, Finger("middle"), Finger("ring"), _pinky];
        int count = 0;
        foreach (int finger in fingers)
            if (finger >= 0) fingers[count++] = finger;
        _fingers = fingers[..count].ToArray();
    }

    private static float3 Unit(float3 v, float3 fallback) =>
        v.LengthSquared() > 1e-8f && float.IsFinite(v.LengthSquared()) ? float3.Normalize(v) : fallback;

    // Only the arm's ancestor chain is needed. Re-evaluate after turning each joint.
    private static float4x4 World(Skeleton skeleton, Span<TransformTRS> pose, int bone)
    {
        float4x4 matrix = float4x4.Identity;
        for (int i = 0; bone >= 0 && i < pose.Length; ++i)
        {
            matrix *= pose[bone].CreateMatrix();
            bone = skeleton.NodeInfo[bone].ParentIndex;
        }
        return matrix;
    }

    private static void Turn(Skeleton skeleton, Span<TransformTRS> pose, int bone, float3 from, float3 to)
    {
        if (from.LengthSquared() < 1e-8f || to.LengthSquared() < 1e-8f) return;
        floatQuat parent = TransformTRS.FromMatrix(World(skeleton, pose, skeleton.NodeInfo[bone].ParentIndex)).Rotation;
        floatQuat inverse = floatQuat.Inverse(parent);
        float3 a = float3.Transform(float3.Normalize(from), inverse);
        float3 b = float3.Transform(float3.Normalize(to), inverse);
        float3 axis = float3.Cross(a, b);
        float w = 1 + float3.Dot(a, b);
        floatQuat delta = w < 1e-5f
            ? floatQuat.CreateFromAxisAngle(Unit(float3.Cross(a, float3.UnitY), float3.UnitX), MathF.PI)
            : floatQuat.Normalize(new floatQuat(axis.X, axis.Y, axis.Z, w));
        pose[bone].Rotation = floatQuat.Normalize(floatQuat.Concatenate(pose[bone].Rotation, delta));
    }

    internal void Aim(Skeleton skeleton, Span<TransformTRS> pose, float3 target)
    {
        float3 shoulder = World(skeleton, pose, _shoulder).Translation;
        float3 elbow = World(skeleton, pose, _elbow).Translation;
        float3 wrist = World(skeleton, pose, _wrist).Translation;
        float upper = (elbow - shoulder).Length(), lower = (wrist - elbow).Length();
        if (upper < .01f || lower < .01f) return;
        float3 aim = Unit(target - shoulder, float3.UnitZ);
        // The visor extends well past the chin. Keep the receiver below its lower
        // edge even when the shot itself is aimed slightly uphill.
        float3 reach = Unit(new float3(MathF.Min(aim.X, .12f) - .57f,
            MathF.Min(-1.05f, aim.Y * .55f - 1.25f), MathF.Max(.08f, aim.Z + .2f)), -float3.UnitY);
        float distance = Math.Clamp(.90f * (upper + lower), MathF.Abs(upper - lower) + .005f, upper + lower - .005f);
        float along = (upper*upper - lower*lower + distance*distance) / (2*distance);
        float bend = MathF.Sqrt(MathF.Max(0, upper*upper - along*along));
        float3 pole = new(-.55f, -1, 0);
        float3 outward = Unit(pole - reach * float3.Dot(pole, reach), -float3.UnitZ);
        Turn(skeleton, pose, _shoulder, elbow - shoulder, reach * along + outward * bend);
        elbow = World(skeleton, pose, _elbow).Translation;
        wrist = World(skeleton, pose, _wrist).Translation;
        Turn(skeleton, pose, _elbow, wrist - elbow, shoulder + reach * distance - elbow);
        if (_index >= 0 && _pinky >= 0)
        {
            float3 index = World(skeleton, pose, _index).Translation;
            float3 pinky = World(skeleton, pose, _pinky).Translation;
            float4x4 frame = Emitter((index + pinky) * .5f, target);
            // The raked grip rises toward the muzzle by 2 cm per 10 cm.
            Turn(skeleton, pose, _wrist, index - pinky, frame.Y.XYZ + .2f * frame.Z.XYZ);
        }
        foreach (int finger in _fingers)
            pose[finger].Rotation = floatQuat.Concatenate(
                Curl, pose[finger].Rotation);
    }

    internal float4x4 Frame(ReadOnlySpan<float4x4> bones, float3 target)
    {
        float3 grip = float3.Zero;
        foreach (int finger in _fingers) grip += bones[finger].Translation;
        if (_fingers.Length > 0) grip /= _fingers.Length;
        else grip = bones[_wrist].Translation + Unit(target - bones[_wrist].Translation, float3.UnitZ) * 3;
        return Emitter(grip, target);
    }

    internal static float4x4 Emitter(float3 grip, float3 target)
    {
        // Aim through the centre of the muzzle, 9.4 cm above and 23.5 cm ahead of the paw.
        float3 ray = Unit(target - grip, float3.UnitZ);
        float3 left = Unit(float3.Cross(float3.UnitY, ray), float3.UnitX);
        float3 top = float3.Cross(ray, left);
        float length = (target - grip).Length();
        float sine = length > 25.4f ? 9.4f / length : 0;
        float cosine = MathF.Sqrt(1 - sine*sine);
        float3 forward = ray * cosine - top * sine;
        float3 up = top * cosine + ray * sine;
        float3 muzzle = grip + up * 9.4f + forward * 23.5f;
        return new float4x4
        {
            X = new float4(left, 0), Y = new float4(up, 0),
            Z = new float4(forward, 0), W = new float4(muzzle, 1)
        };
    }
}
