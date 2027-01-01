using System.Diagnostics;
using System.Reflection;
using Brutal.Numerics;
using Core;
using KSA;
using RenderCore;
using RenderCore.Animation;

namespace Stargato;

/// <summary>One render prop shared by successive EVA kittens. Bind and release outside rendering.</summary>
internal static class Projector
{
    private static readonly FieldInfo? Avatar = typeof(KittenRenderable).GetField(
        "_characterAvatar", BindingFlags.NonPublic | BindingFlags.Instance);
    private static Mesh? _mesh;
    private static KittenEva? _kitten;
    private static Hand? _hand;
    private static float3 _muzzleBody;
    private static ulong _frame = ulong.MaxValue;
    internal static string? Failure { get; private set; }

    // KSA snapshots the material handle in its mesh constructor. Switch only this instance's
    // handle, leaving both the GLB and the shared material objects untouched.
    private sealed class Mesh(SuperMeshRenderSystem system) : StaticMeshRenderable(
        system.MeshRendererStaticPbr, new AssetName("OutOfOptions_Stargato_Projector"),
        system.MeshRendererStaticPrePass)
    {
        private readonly Dictionary<(string, bool), int> _handles = [];
        internal void Charge(Lamp lamp, bool solid)
        {
            if (!_handles.TryGetValue((lamp.Name, solid), out var id))
            {
                id = Program.Instance.SuperMeshRenderSystem.MaterialSystem
                    .GetOrLoad(new AssetName("OutOfOptions_Stargato_" + lamp.Name + (solid ? "" : "Dashed"))).Handle;
                _handles.Add((lamp.Name, solid), id);
            }
            // The shared housing keeps its baked finish. Only the second GLB mesh lights up.
            MaterialIndices[1] = id;
        }
    }

    internal static void Update(KittenEva? kitten, double3 aimPointCcf, bool nextSolid)
    {
        if (kitten is null || kitten.IsDisposed || Program.EditorFlag ||
            kitten.LocomotionState.Mode is LocomotionMode.Ladder or LocomotionMode.Swimming)
        {
            Unbind();
            return;
        }
        if (!ReferenceEquals(_kitten, kitten))
        {
            Unbind();
            _kitten = kitten;
        }
        // Do not retry loading missing content every frame. Stowing clears the failure.
        if (Failure != null)
        {
            Detach();
            return;
        }
        try
        {
            _mesh ??= new Mesh(Program.Instance.SuperMeshRenderSystem);
            _mesh.Charge(Lamp.For(Mod.Channel), nextSolid);
            if (_hand == null)
            {
                if (Avatar?.GetValue(kitten.Renderable) is not CharacterAvatar avatar)
                    throw new InvalidOperationException("Cannot find the EVA avatar.");
                _hand = new Hand(avatar);
                avatar.Core.CharacterModel.AnimProcessors.Add(_hand);
                avatar.Attachments.Mmu.Enabled = false;
            }
            double3 offset = aimPointCcf - PositionCcf(kitten);
            float3 body = float3.Pack(double3.Transform(offset, doubleQuat.Inverse(BodyToCcf(kitten))));
            // Inverse of KittenRenderable.ModelToBodyMatrix, with the EVA COM offset restored.
            float3 assembly = (body + kitten.CenterOfMassAsmbF) / _hand.Avatar.Core.Scale;
            _hand.Track(new float3(-assembly.Y, -assembly.Z, assembly.X));
        }
        catch (Exception error)
        {
            Failure = $"Cannot equip the projector. {error.Message}";
            Detach();
        }
    }

    private static double3 PositionCcf(KittenEva kitten) =>
        double3.Transform(kitten.GetPositionCce(), kitten.Parent.GetCce2Ccf());
    private static doubleQuat BodyToCcf(KittenEva kitten) =>
        doubleQuat.Concatenate(kitten.Body2Cce, kitten.Parent.GetCce2Ccf());


    internal static bool TryGetMuzzle(out double3 muzzleCcf)
    {
        muzzleCcf = default;
        if (_kitten is not { IsDisposed: false } kitten || Failure != null ||
            _frame > Program.FrameNumber || Program.FrameNumber - _frame > 1) return false;
        muzzleCcf = PositionCcf(kitten) + double3.Transform(double3.Unpack(_muzzleBody), BodyToCcf(kitten));
        return double.IsFinite(muzzleCcf.LengthSquared());
    }

    private static void Detach()
    {
        if (_hand != null)
        {
            _hand.Avatar.Core.CharacterModel.AnimProcessors.Remove(_hand);
            if (_hand.RestoreMmu) _hand.Avatar.Attachments.Mmu.Enabled = true;
            _hand = null;
        }
        _frame = ulong.MaxValue;
    }

    internal static void Unbind()
    {
        Detach();
        _kitten = null;
        Failure = null;
    }

    internal static void Dispose()
    {
        Unbind();
        _mesh?.Dispose();
        _mesh = null;
    }

    private sealed class Hand(CharacterAvatar avatar) : IAnimProcessor
    {
        internal readonly CharacterAvatar Avatar = avatar;
        internal readonly bool RestoreMmu = avatar.Attachments.Mmu.Enabled;
        private float3 Target;
        private AimMotion _motion;
        private long _lastUpdate = Stopwatch.GetTimestamp();

        // Run once per player frame, even while paused. All portal views and
        // both animation callbacks share this exact pose target.
        internal void Track(float3 target)
        {
            long now = Stopwatch.GetTimestamp();
            Target = _motion.Step(target, (float)Stopwatch.GetElapsedTime(_lastUpdate, now).TotalSeconds);
            _lastUpdate = now;
        }

        private readonly ProjectorPose _pose = new(avatar.Core.CharacterModel.Skeleton);
        public float Priority => 5f;
        public bool ShouldUpdate { get; set; } = true;
        public bool CanCacheAnimation => true;

        public void UpdateLocalPose(float4x4 transform, Skeleton skeleton, Span<TransformTRS> localPose, float dt)
        {
            if (Failure != null) return;
            using var zone = Performance.Measure(Performance.Cpu.Pose);
            try { _pose.Aim(skeleton, localPose, Target); }
            catch (Exception error) { Failure = $"Cannot pose the paw. {error.Message}"; }
        }

        public void UpdateSkeleton(float4x4 transform, Skeleton skeleton, float dt)
        {
            if (Failure != null || _mesh == null || _kitten is not { IsDisposed: false } kitten) return;
            try
            {
                using var zone = Performance.Measure(Performance.Cpu.Pose);
                IViewport viewport = Program.RenderedViewport;
                if (Program.EditorFlag || viewport.Type is not (ViewportType.Main or ViewportType.Secondary)) return;
                // Use the final knuckles in this view. The mesh is in metres, the rig in centimetres.
                float4x4 frame = _pose.Frame(skeleton.WorldTransforms, Target);
                _mesh.Transform = float4x4.CreateScale(100f) * frame * transform;
                _mesh.Draw(Program.Instance.SuperMeshRenderSystem.ViewForViewport(viewport));
                if (!ReferenceEquals(viewport, Program.MainViewport)) return;
                float3 p = frame.Translation * Avatar.Core.Scale;
                _muzzleBody = new float3(p.Z, -p.X, -p.Y) - kitten.CenterOfMassAsmbF;
                _frame = Program.FrameNumber;
            }
            catch (Exception error) { Failure = $"Cannot draw the projector. {error.Message}"; }
        }
    }
}
