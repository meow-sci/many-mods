using Brutal.Numerics;
using HarmonyLib;
using KSA;
using RenderCore;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    private static PbrMaterialReference? armMaterial;

    [HarmonyPatch(typeof(PartTree), nameof(PartTree.UpdateRenderData))]
    private static class Retrieval
    {
        static void Postfix(PartTree __instance, in double4x4 matrixAsmb2Ego, bool isEditedVehicle,
            IViewport viewport, int frameIndex)
        {
            if (isEditedVehicle || viewport.Is(ViewportType.CharacterPortrait) ||
                !TryGetFrom(__instance.States, out var list)) return;
            using var zone = Performance.Measure(Performance.Cpu.Submissions);
            if (zone.IsOpen) Performance.BeginSubmissions();
            bool display = viewport.IsMain() && viewport.HasAny(ViewportOptionFlags.RenderPartModels);
            foreach (var tube in list.Modules)
            {
                bool arm = tube.Busy && !tube.Waking && tube.progress is > ReachStart and < Docked;
                if (!display && !arm) continue;
                var matrix = tube.Parent.MatrixAsmb2Ego(in matrixAsmb2Ego);
                if (display) tube.DrawDisplay(in matrix, viewport, zone.IsOpen);
                bool guide = viewport.IsMain() && list.GetState(tube).ShowCone;
                if (!arm && !guide) continue;
                // Bound the full 15 m reach, including the curling tip and hose bend.
                var camera = viewport.GetCamera();
                var origin = Glass.Transform(matrix);
                if (guide && !camera.IsSphereOutsideFrustum(origin, Reach)) tube.DrawCone(matrix);
                if (arm && !camera.IsSphereOutsideFrustum(origin, Reach + 3 * Math.Max(1, tube.Parent.ScaleTotal.X)))
                    tube.RenderArm(matrix, viewport, frameIndex);
            }
        }
    }

    // Reuse the swept hose renderer without registering a fluid connection.
    private void RenderArm(double4x4 matrix, IViewport viewport, int frameIndex)
    {
        using var zone = Performance.Measure(Performance.Cpu.Arm);
        var t = progress;
        var length = Ease(t, ReachStart, .183) - Ease(t, .29, Docked);
        if (length < .01) return;
        var port = new double3(.48, .41, -.83);
        var waist = Waist(t, out var suit);
        var side = double3.UnitY.Transform(suit);
        var forward = double3.UnitX.Transform(suit);
        var tip = port + (waist - side * .18 - port) * length;
        var flex = Math.Min(.48, (tip - port).Length() * .2) * (1 - .65 * Ease(t, .18, .24));
        var mat = armMaterial;
        if (mat?.DiffuseReference?.Value == null || mat.NormalReference?.Value == null || mat.PBRMap?.Value == null) return;
        var data = new SplineRenderer.PerDrawData
        {
            AlbedoTextureIndex = mat.DiffuseReference.Value.BindlessHandle,
            NormalTextureIndex = mat.NormalReference.Value.BindlessHandle,
            PbrTextureIndex = mat.PBRMap.Value.BindlessHandle
        };

        void Sweep(ReadOnlySpan<double3> path, float radius, float tile)
        {
            Span<float3> points = stackalloc float3[path.Length];
            for (int i = 0; i < path.Length; ++i) points[i] = float3.Pack(path[i].Transform(matrix));
            Span<SplineRenderer.TRSComponents> samples = stackalloc SplineRenderer.TRSComponents[40];
            // The short curling fingers need less longitudinal subdivision.
            if (path.Length == 4) samples = samples[..16];
            SplineCurve.BuildSamples(points, samples);
            float metres = 0;
            for (int i = 1; i < samples.Length; ++i)
                metres += (samples[i].Position - samples[i-1].Position).Length();
            if (metres < .001f) return;
            var patch = new SplineRenderer.AtlasPatch(new float2(.005f, tile + .005f),
                new float2(.24f, 0), new float2(0, .24f));
            var tint = tile == 0 ? new float4(1, .16f, .09f, 1) : new float4(.38f, .45f, .54f, 1);
            const int sides = 10;
            SplineRenderer.AddTube(samples, tint, new float2(1, metres / .18f), radius,
                sides, in data, viewport, frameIndex, patch);
            if (zone.IsOpen) Performance.AddSweep(samples.Length, sides);
        }

        // A travelling bend straightens under tension. Two red prongs curl
        // in the kitten's frame so the grasp follows a tumbling suit.
        var bend = new double3(Math.Sin(42 * t), Math.Cos(42 * t), -.55) * flex;
        var delta = tip - port;
        Sweep([port, port + delta * .22 + bend, port + delta * .55 - bend * .65,
            tip - delta * .14 + side * -.06, tip], .045f, .25f);
        var curl = Ease(t, .177, Contact) - Ease(t, .278, .295);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var across = forward * (.21 * sign * length);
            var wrap = side * (.18 * length);
            Sweep([tip, tip + across * .8 + wrap * .22, tip + across + wrap * (1 + .32 * curl),
                tip + across * (1.42 - .94 * curl) + wrap * (1.3 + .57 * curl)], .027f, 0);
        }
    }
}
