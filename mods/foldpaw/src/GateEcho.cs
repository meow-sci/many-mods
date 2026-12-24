using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static partial class GateViews
{
    private static bool EchoEnabled { get; set; } = true;
    internal static int EchoCount { get; private set; }
    internal static void ResetCount() => EchoCount = 0;

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_characterAvatar")]
    private static extern ref CharacterAvatar Avatar(KittenRenderable kitten);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MemberwiseClone")]
    private static extern object Snapshot(object source);

    // Draw the already skinned model a second time in the same pass. KSA's Draw copies
    // the transform and skinning index into its instance bucket. The temporary wrappers
    // only borrow mesh handles and skeleton data. They must never own or dispose them.
    private static void AfterKitten(KittenRenderable __instance, IViewport viewport)
    {
        if (!EchoEnabled || !viewport.IsMain() || Mod.Owner is not { } kitten ||
            !ReferenceEquals(kitten.Renderable, __instance) || _body == null ||
            LiveCount != 2 || !NativeReady)
            return;
        try
        {
            kitten.GetPhysicsStates().GetStatesCcf(out var center, out _, out _);
            if (Pink.Gate is not { } a || Yellow.Gate is not { } b)
                return;
            if (!Straddling(a, center))
            {
                if (!Straddling(b, center))
                    return;
                (a, b) = (b, a);
            }
            var rotation = _body.GetCcf2Cce();
            var inverse = rotation.Inverse();
            var eye = _body.GetPositionCce(viewport.GetCamera()).Transform(inverse);
            // Only a front-facing exit can occlude the still-submerged half.
            if (b.Depth(eye) <= .1 || !(b == Pink.Gate ? Pink.Posed : Yellow.Posed))
                return;
            double3 MapAxis(double3 v) => a.MapDirection(v.Transform(inverse), b).Transform(rotation);
            var map = new double4x4
            {
                X = new double4(MapAxis(double3.UnitX), 0),
                Y = new double4(MapAxis(double3.UnitY), 0),
                Z = new double4(MapAxis(double3.UnitZ), 0),
                W = new double4((a.MapPoint(eye, b) - eye).Transform(rotation), 1)
            };
            var transfer = float4x4.Pack(in map);
            var view = Program.Instance.SuperMeshRenderSystem.ViewForViewport(viewport);

            void DrawAnimated(AnimatedRenderable? source)
            {
                if (source == null)
                    return;
                var echo = (AnimatedRenderable)Snapshot(source);
                echo.Transform *= transfer;
                echo.CastShadows = false;
                echo.Draw(view);
            }

            void DrawStatic(StaticMeshRenderable? source)
            {
                if (source == null)
                    return;
                var echo = (StaticMeshRenderable)Snapshot(source);
                echo.Transform *= transfer;
                echo.CastShadows = false;
                echo.Draw(view);
            }

            var avatar = Avatar(__instance);
            DrawAnimated(avatar.Core.CharacterModel);
            DrawStatic(Projector.MainViewMesh);
            var attachments = avatar.Attachments;
            if (attachments.Helmet.HasAttachment)
            {
                DrawStatic(attachments.Helmet.HelmetMesh);
                DrawStatic(attachments.Helmet.VisorMesh);
            }
            if (attachments.Mmu.HasAttachment)
                DrawAnimated(attachments.Mmu.MmuMesh);
            foreach (var item in attachments.CosmeticAttachments)
                DrawStatic(item.Mesh);
            EchoCount++;
        }
        catch (Exception ex)
        {
            EchoEnabled = false;
            Report("crossing copy", ex);
        }
    }

    private static bool Straddling(Gate gate, double3 center)
    {
        double d = gate.Depth(center);
        return d is >= 0 and < .55
            && Math.Abs(double3.Dot(center - gate.Center, gate.Right)) < Gate.HalfWidth
            && Math.Abs(double3.Dot(center - gate.Center, gate.Up)) < Gate.HalfHeight;
    }
}
