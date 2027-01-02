using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace OutOfOptions.Lifeline;

// The avatar draws after the part buffers upload. Submit just our fitting
// beforehand so it appears on each EVA, independently of the number of clips.
[HarmonyPatch(typeof(PartModelRenderer),nameof(PartModelRenderer.UpdateRenderData))]
internal static class Backpack
{
    internal static PartModel? Model;
    private static readonly double4x4 Mount = double4x4.CreateFromQuaternion(Lifelines.Backwards) *
        double4x4.CreateTranslation(Lifelines.Plate);

    static void Prefix(IViewport viewport,int frameIndex)
    {
        if (Model == null || !viewport.IsMain() || !viewport.HasAny(ViewportOptionFlags.RenderPartModels)) return;
        var camera = viewport.GetCamera();
        foreach (var vehicle in Program.VehiclesInFrame)
        {
            if (vehicle is not KittenEva eva || eva.IsDisposed) continue;
            var pose = Mount*eva.GetMatrixAsmb2Ego(camera);
            if (pose.Translation.Length() > 48 || camera.IsSphereOutsideFrustum(pose.Translation,.2)) continue;
            Model.AddInstance(new PartModel.PerInstanceData { ModelMatrix = float4x4.Pack(in pose) }, viewport,frameIndex);
        }
    }
}
