using Brutal.Numerics;
using KSA;
using RenderCore;

namespace MeowSci.DancePartyLib;

/// <summary>One independent visual timeline per native MMU. Matrices are in
/// character model centimetres, with +Y up and -Z behind the boots.</summary>
public sealed class PackMotion
{
    private readonly AnimatedRenderable _body;
    private readonly int _socket;
    private readonly float4x4 _mount;
    private readonly TransformTRS _rest;
    private TransformTRS _start;
    private float _time;
    private bool _returning;

    public AnimatedRenderable Mesh { get; }
    public string Stage => _returning ? "Returning" : _time < .32f ? "Dropping" :
        _time < .54f ? "Settling" : "Down";

    internal PackMotion(CharacterAvatar avatar, AnimatedRenderable mesh)
    {
        Mesh = mesh;
        _body = avatar.Core.CharacterModel;
        var mmu = avatar.Attachments.Mmu;
        _socket = mmu.SocketIndex;
        _mount = mmu.Transform * float4x4.CreateRotationZ(-MathF.PI / 2)
            * float4x4.CreateRotationX(-MathF.PI / 2);
        var rig = _body.Skeleton;
        var neutral = _mount;
        for (int i = _socket; i >= 0; i = rig.GetBoneInfo(i).ParentIndex)
        {
            neutral *= rig.DefaultLocalPose![i];
            if (i == 0) break;
        }
        _rest = TransformTRS.FromMatrix(neutral);
        _start = Attached();
    }

    private TransformTRS Attached() =>
        TransformTRS.FromMatrix(_mount * _body.Skeleton.WorldTransformList[_socket]);

    public bool Advance(float dt)
    {
        if (float.IsFinite(dt) && dt > 0) _time = Math.Min(_time + dt, 1);
        return !_returning || _time < .2f;
    }

    public void Drop()
    {
        if (!_returning) return;
        _start = Pose();
        _returning = false;
        _time = 0;
    }

    public void Return()
    {
        if (_returning) return;
        _start = Pose();
        _returning = true;
        _time = 0;
    }

    private static float Ease(float value)
    {
        float t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private TransformTRS Pose()
    {
        if (_returning)
        {
            float t = Ease(_time / .2f);
            var up = TransformTRS.Lerp(_start, Attached(), t);
            up.Translation.Y += 4.5f * MathF.Sin(MathF.PI * t);
            return up;
        }
        // Release the straps early, so the first arm sweep has room. The
        // rest mesh's sole is 11 cm above the foot plane. Rock about that edge.
        float slide = 1 - MathF.Pow(1 - Math.Min(_time / .28f, 1), 3);
        float fall = Math.Clamp((_time - .055f) / .265f, 0, 1);
        float settle = Math.Clamp((_time - .32f) / .22f, 0, 1);
        float rock = MathF.Sin(settle * 2 * MathF.PI) * (1 - settle);
        float tilt = -.13f * MathF.Sin(fall * MathF.PI) + .092f * rock;
        var pose = TransformTRS.Lerp(_start, _rest, slide);
        var pivot = new float3(0, 11, -21);
        var offset = new float3(1.3f * rock, -11 * fall * fall + MathF.Abs(rock) * 1.4f, -54 * slide);
        return TransformTRS.FromMatrix(pose.CreateMatrix() * float4x4.CreateTranslation(-pivot)
            * float4x4.CreateRotationX(tilt) * float4x4.CreateTranslation(pivot + offset));
    }

    // KSA has just set the socket transform for this viewport. Keep its arm
    // retract animation, materials and labels, replacing only the rigid pose.
    public void Draw() => Mesh.Transform = Pose().CreateMatrix() * _body.Transform;
}
