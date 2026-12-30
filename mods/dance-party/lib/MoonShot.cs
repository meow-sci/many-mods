using Brutal.Numerics;
using Core;
using KSA;
using RenderCore;
using RenderCore.Systems;

namespace MeowSci.DancePartyLib;

/// <summary>A paired rigid prop track in the EVA model's centimetres. The two objects
/// share the character clock until the ball is handed to the vehicle solver.</summary>
internal sealed class MoonShot : IDisposable
{
    private readonly record struct Key(TransformTRS Wedge, float3 Ball, float Scale);
    private readonly Key[] _keys;
    private readonly int _impact, _release;
    private readonly float _rate;
    private readonly float3 _velocity;
    private readonly StaticMeshRenderable _club, _ball;
    private float4x4 _clubPose, _ballPose;
    private bool _clubVisible;
    private int _releasedLoop = -1;
    private const float Spin = 16.2f;
    public bool BallVisible { get; private set; }

    public MoonShot(float duration)
    {
        using var stream = typeof(MoonShot).Assembly.GetManifestResourceStream("Moon Shot.prop")!;
        using var reader = new BinaryReader(stream);
        float3 Vector() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("GLF1"u8))
            throw new InvalidDataException("Missing golf prop header.");
        int count = reader.ReadInt32();
        if (count < 2 || reader.ReadSingle() != duration || stream.Length != 32 + 48L * count)
            throw new InvalidDataException("Golf props do not match the animation.");
        _rate = (count - 1) / duration;
        _impact = reader.ReadInt32();
        _release = reader.ReadInt32();
        _velocity = Vector();
        if (_impact <= 0 || _release <= _impact || _release >= count ||
            _velocity.Length() is not (>= 100 and <= 1000))
            throw new InvalidDataException("Invalid golf launch.");
        _keys = new Key[count];
        for (int i = 0; i < count; i++)
        {
            var club = new TransformTRS
            {
                Translation = Vector(),
                Rotation = new floatQuat(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                Scale = float3.One * reader.ReadSingle()
            };
            _keys[i] = new Key(club, Vector(), reader.ReadSingle());
        }
        var system = Program.Instance.SuperMeshRenderSystem;
        StaticMeshRenderable Load(string id) =>
            new(system.MeshRendererStaticPbr, new AssetName(id), system.MeshRendererStaticPrePass);
        _club = Load("DanceParty_Wedge");
        try { _ball = Load("DanceParty_GolfBall"); }
        catch { _club.Dispose(); throw; }
    }

    public void Sample(KittenEva owner, Playback clock, float scale)
    {
        float cursor = Math.Min(clock.Phase * _rate, _keys.Length - 1);
        int i = Math.Min((int)cursor, _keys.Length - 2);
        var a = _keys[i];
        var b = _keys[i + 1];
        float t = cursor - i;
        var club = TransformTRS.Lerp(a.Wedge, b.Wedge, t);
        _clubPose = club.CreateMatrix();
        _clubVisible = club.Scale.X > .001f;
        float size = float.Lerp(a.Scale, b.Scale, t);
        BallVisible = size > .001f && _releasedLoop != clock.Loops;
        if (!BallVisible) return;
        float flight = Math.Max(0, (cursor - _impact) / _rate);
        var center = flight == 0 ? float3.Lerp(a.Ball, b.Ball, t) :
            Flight(owner, flight, scale).Center;
        _ballPose = float4x4.CreateScale(size) * float4x4.CreateRotationY(-Spin * flight)
            * float4x4.CreateRotationX(MathF.PI / 2) * float4x4.CreateTranslation(center);
    }

    private (float3 Center, float3 Speed) Flight(KittenEva owner, float time, float scale)
    {
        // The preview is lunar. Replace its acceleration for the brief airborne
        // segment, preserving both position and slope at the native handoff.
        var dv = float3.UnitY * (owner.LocomotionState.GravityMagnitude * time / scale);
        return (_keys[_impact].Ball + (_velocity - dv * .5f) * time, _velocity - dv);
    }

    public void Release(KittenEva owner, Playback clock, float scale)
    {
        if (_releasedLoop == clock.Loops || clock.Phase * _rate < _release) return;
        _releasedLoop = clock.Loops;
        BallVisible = false;
        float time = clock.Phase - _impact / _rate;
        // Do not replay old events after a time warp or outside local physics.
        if (time > .5f || owner.IsDisposed || !owner.HasPhysicsBubble) return;
        var (center, speed) = Flight(owner, time, scale);
        var axes = float4x4.CreateRotationX(-MathF.PI / 2) * float4x4.CreateRotationZ(-MathF.PI / 2);
        var orientation = float4x4.CreateRotationY(-Spin * time) * float4x4.CreateRotationX(MathF.PI / 2) * axes;
        GolfBalls.Launch(owner, float3.Transform(center * scale, axes),
            float3.Transform(speed * scale, axes), float3.Transform(float3.UnitZ * Spin, axes),
            floatQuat.CreateFromRotationMatrix(orientation));
    }

    public void Draw(float4x4 model, ViewHandle view)
    {
        if (_clubVisible)
        {
            _club.Transform = _clubPose * model;
            _club.Draw(view);
        }
        if (BallVisible)
        {
            _ball.Transform = _ballPose * model;
            _ball.Draw(view);
        }
    }

    public void Dispose()
    {
        _ball.Dispose();
        _club.Dispose();
    }
}
