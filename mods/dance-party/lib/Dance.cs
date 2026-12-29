using System.Reflection;
using Brutal.Numerics;
using KSA;
using RenderCore;
using RenderCore.Animation;
using RenderCore.Systems;

namespace MeowSci.DancePartyLib;

/// <summary>Replace locomotion with the rest pose, let KSA animate the face,
/// then apply only the joints keyed in Blender.</summary>
public sealed class Dance : IAnimProcessor, IDisposable
{
    private static readonly FieldInfo? Avatar = typeof(KittenRenderable)
        .GetField("_characterAvatar", BindingFlags.NonPublic | BindingFlags.Instance);
    private readonly KittenEva _owner;
    private readonly KittenRenderable _renderable;
    private readonly CharacterAvatar _avatar;
    private readonly AnimatedRenderable _model;
    private readonly BlenderClip _clip;
    private readonly Playback _clock;
    private readonly RestPose _restPose;
    private readonly NeatCamera? _camera;

    public bool CameraVisible => _camera?.Visible == true;
    public int Flashes => _camera?.Flashes ?? 0;

    public void DrawProp(AnimatedRenderable model, ViewHandle view)
    {
        if (model == _model) _camera?.Draw(model.Transform, view);
    }

    private sealed class RestPose(BlenderClip clip) : IAnimProcessor
    {
        public float Priority => 1;
        public bool ShouldUpdate { get; set; } = true;
        public bool CanCacheAnimation => false;

        public void UpdateLocalPose(float4x4 transform, Skeleton skeleton, Span<TransformTRS> localPose, float dt)
            => clip.ResetPose(localPose);

        public void UpdateSkeleton(float4x4 transform, Skeleton skeleton, float dt) { }
    }

    public float Priority => 1;
    public bool ShouldUpdate { get; set; } = true;
    public bool CanCacheAnimation => false;
    public string Name { get; }
    public float Duration => _clip.AnimLength;
    public float Phase => _clock.Phase;
    public int Loops => _clock.Loops;
    public AnimatedRenderable? HiddenPack { get; }

    public static bool Moving(KittenEva kitten) => kitten.GetTranslateInput() ||
        (kitten.FlightComputer.RCSMode == FlightComputerRCSMode.Enabled &&
         kitten.GetThrusterFlags() != ThrusterMapFlags.None);

    public bool CanContinue(KittenEva? kitten) => !_clock.Finished && kitten == _owner && !_owner.IsDisposed &&
        _owner.Renderable == _renderable && Avatar?.GetValue(_renderable) == _avatar && !Moving(_owner);

    public Dance(KittenEva owner, Routine routine, bool loop)
    {
        _owner = owner;
        _renderable = owner.Renderable;
        _avatar = Avatar?.GetValue(_renderable) as CharacterAvatar
            ?? throw new InvalidOperationException("EVA avatar unavailable.");
        _model = _avatar.Core.CharacterModel;
        using var stream = routine.Open();
        _clip = new BlenderClip(stream, _model.Skeleton);
        _clock = new Playback(Duration, loop);
        Name = routine.Name;
        if (Name == Routine.Neat) _camera = new NeatCamera(Duration);
        if (routine.HidePack) HiddenPack = _avatar.Attachments.Mmu.MmuMesh;
        // CatExpressionAnim writes the entire Head_M subtree. Put the authored
        // head rotation back after that pass without touching unkeyed facial bones.
        _restPose = new RestPose(_clip);
        _model.AnimProcessors.Insert(0, _restPose);
        _model.AnimProcessors.Add(this);
    }

    // Neat needs this frame's pose before KSA uploads its light list.
    public void PrepareProp()
    {
        if (_camera == null) return;
        _clock.Advance((float)(Program.GetPlayerDeltaTime() * Universe.GetSimulationSpeed() * Universe.GetAchivedSpeedFraction()));
        _camera.Sample(Phase);
        _camera.SubmitFlash(_owner, _avatar.Core.Scale);
    }

    public void UpdateLocalPose(float4x4 transform, Skeleton skeleton, Span<TransformTRS> localPose, float dt)
    {
        if (_camera == null)
        {
            // KittenRenderable supplies simulation time scaled for walking speed.
            var gait = _renderable.GroundAnimPlaybackRate;
            _clock.Advance(gait > 0 ? dt / gait : dt);
        }
        _clip.Sample(Phase, localPose);
    }

    public void UpdateSkeleton(float4x4 transform, Skeleton skeleton, float dt) { }

    public void Dispose()
    {
        _model.AnimProcessors.Remove(this);
        _model.AnimProcessors.Remove(_restPose);
        _camera?.Dispose();
    }
}
