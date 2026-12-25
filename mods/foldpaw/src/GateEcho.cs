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
        if (!EchoEnabled || !viewport.IsMain() || LiveCount == 0 || !NativeReady ||
            Universe.CurrentSystem is not { } system) return;
        try
        {
            KittenEva? kitten = null;
            foreach (var item in system.All.AsSpan())
                if (item is KittenEva { IsDisposed: false } actor && ReferenceEquals(actor.Renderable, __instance))
                { kitten = actor; break; }
            if (kitten?.Parent is not Celestial body) return;
            kitten.GetPhysicsStates().GetStatesCcf(out var center, out _, out _);
            var rotation = body.GetCcf2Cce();
            var inverse = rotation.Inverse();
            var eye = body.GetPositionCce(viewport.GetCamera()).Transform(inverse);
            // Look for a visible exit whose linked entry the actor is straddling.
            Lens? target = null;
            foreach (var lens in Lenses)
                if (lens.Body == body && lens.Posed && lens.Gate is { } dest && dest.Depth(eye) > .1 &&
                    lens.Exit is { } src && Straddling(src.Transit, center))
                { target = lens; break; }
            if (target?.Exit is not { } a || target.Gate is not { } b) return;
            a = a.Transit;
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
            if (kitten == Mod.Owner) DrawStatic(Projector.MainViewMesh);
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
