using Brutal.Numerics;
using KSA;

namespace AgentBridge.Game;

/// <summary>Game caches keep models by template key. Reuse keys across scenes without retaining their resources.</summary>
internal sealed class StudioSlot(int index)
{
    private PartModel? _part;
    private PartModelGlass? _glass;
    private StaticObjectModel? _facility;

    internal void Prepare(StudioAssets.RenderKind kind)
    {
        switch (kind)
        {
            case StudioAssets.RenderKind.Part:
                _part ??= PartModel.Get(new PartModelModule.Template { Key = $"AgentBridge.Studio.{index}" });
                break;
            case StudioAssets.RenderKind.Glass:
                _glass ??= PartModelGlass.Get(new PartModelGlassModule.Template { Key = $"AgentBridge.Studio.Glass.{index}" });
                break;
            case StudioAssets.RenderKind.Static:
                _facility ??= StaticObjectModel.Get(new PartModelModule.Template { Key = $"AgentBridge.Studio.Static.{index}" });
                break;
        }
    }

    internal void Attach(StudioAssets.Draw draw)
    {
        switch (draw.Kind)
        {
            case StudioAssets.RenderKind.Part:
                _part!.Template = draw.Template;
                break;
            case StudioAssets.RenderKind.Glass:
                _glass!.Template.Material = draw.Template.Material;
                _glass.Template.Mesh = draw.Template.Mesh;
                break;
            case StudioAssets.RenderKind.Static:
                _facility!.Template.Material = draw.Template.Material;
                _facility.Template.Mesh = draw.Template.Mesh;
                break;
        }
    }

    internal void Detach()
    {
        if (_part != null)
        {
            _part.ClearInstanceLists();
            _part.Template.Mesh = null;
            _part.Template.Material = null;
        }
        if (_glass != null)
        {
            foreach (var data in _glass.ViewportDataLookup.Values)
            {
                data.InstanceList.Clear();
                data.RayTraceTransforms.Clear();
            }
            _glass.Template.Mesh = null;
            _glass.Template.Material = null;
        }
        if (_facility != null)
        {
            _facility.Template.Material = null;
            _facility.Template.Mesh = null;
        }
    }

    internal void Submit(StudioAssets.Draw draw, StudioView view, double elapsed, in double4x4 toEgo, IViewport viewport, int frame)
    {
        var matrix = float4x4.Pack(draw.Motion.Sample(view.Phase, elapsed) * toEgo);
        switch (draw.Kind)
        {
            case StudioAssets.RenderKind.Part:
                // PartTreeRenderData.ComputeOwnerDynamicState sets bit 6 for IsLightSwitchedOff.
                _part!.AddInstance(new PartModel.PerInstanceData
                {
                    ModelMatrix = matrix, StateBitFlag = view.Emission ? 0 : 1 << 6
                }, viewport, frame);
                break;
            case StudioAssets.RenderKind.Glass:
                if (view.Glass)
                    _glass!.AddInstance(new PartModelGlass.PerInstanceData { ModelMatrix = matrix }, viewport, frame);
                break;
            case StudioAssets.RenderKind.Static:
                if (view.Glass || _facility!.Bucket != StaticObjectModel.DrawBucket.Blended)
                    _facility!.AddInstance(new StaticObjectModel.PerInstanceData { ModelMatrix = matrix }, viewport);
                break;
        }
    }
}
