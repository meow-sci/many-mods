using System.Reflection;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using HarmonyLib;
using KSA;
using KSA.Rendering.Planet;

namespace Blasto.Rendering;

/// <summary>Typed references fail immediately if a pinned game integration field changes.</summary>
internal static class TerrainAccess
{
    public static readonly AccessTools.FieldRef<PlanetRenderer, Renderer> Renderer =
        AccessTools.FieldRefAccess<PlanetRenderer, Renderer>("_renderer");
    public static readonly AccessTools.FieldRef<PlanetRenderer, VkPipelineLayout> Layout =
        AccessTools.FieldRefAccess<PlanetRenderer, VkPipelineLayout>("_renderPipelineLayout");
    public static readonly AccessTools.FieldRef<PlanetRenderer, ShaderStages> Stages =
        AccessTools.FieldRefAccess<PlanetRenderer, ShaderStages>("_renderShaderStages");
    // KSA 5801+: separate hardware-tessellation and depth pre-pass stage sets (null without tessellation support).
    public static readonly AccessTools.FieldRef<PlanetRenderer, ShaderStages?> TessellationStages =
        AccessTools.FieldRefAccess<PlanetRenderer, ShaderStages?>("_tessellationRenderShaderStages");
    public static readonly AccessTools.FieldRef<PlanetRenderer, ShaderStages> PrePassStages =
        AccessTools.FieldRefAccess<PlanetRenderer, ShaderStages>("_prePassShaderStages");
    public static readonly AccessTools.FieldRef<PlanetRenderer, ShaderStages?> TessellationPrePassStages =
        AccessTools.FieldRefAccess<PlanetRenderer, ShaderStages?>("_tessellationPrePassShaderStages");
    // KSA 5967+: planet shadows are computed in a screen-space shadow pre-pass (PlanetVert + PlanetShadowPrePassFrag),
    // which CreateRenderPipelines builds alongside the forward and depth pre-pass pipelines.
    public static readonly AccessTools.FieldRef<PlanetRenderer, ShaderStages> ShadowPrePassStages =
        AccessTools.FieldRefAccess<PlanetRenderer, ShaderStages>("_shadowPrePassShaderStages");
    public static readonly AccessTools.FieldRef<PlanetRenderer, ShaderStages?> TessellationShadowPrePassStages =
        AccessTools.FieldRefAccess<PlanetRenderer, ShaderStages?>("_tessellationShadowPrePassShaderStages");
    public static readonly AccessTools.FieldRef<PlanetRenderer, DescriptorSetLayoutEx> SetLayout =
        AccessTools.FieldRefAccess<PlanetRenderer, DescriptorSetLayoutEx>("_renderDescriptorSetLayout");
    public static readonly AccessTools.FieldRef<PlanetRenderer, PlanetViewportData[]> Viewports =
        AccessTools.FieldRefAccess<PlanetRenderer, PlanetViewportData[]>("_planetViewportData");

    // The ten terrain pipelines CreateRenderPipelines writes (KSA 6067). Render selects one forward pipeline among
    // solid/wire/solid-equal (after the depth pre-pass) and their hardware-tessellation twins.
    private static readonly AccessTools.FieldRef<PlanetRenderer, VkPipeline>[] PipelineFields =
        TerrainPipelines.FieldNames.Select(name => AccessTools.FieldRefAccess<PlanetRenderer, VkPipeline>(name)).ToArray();

    public static readonly MethodInfo Build = AccessTools.DeclaredMethod(typeof(PlanetRenderer), "BuildRenderPipeline")
        ?? throw new MissingMethodException("PlanetRenderer.BuildRenderPipeline");
    // KSA 5967+: (forward stages, depth pre-pass stages, shadow pre-pass stages, tessellation).
    public static readonly MethodInfo CreatePipelines = AccessTools.DeclaredMethod(typeof(PlanetRenderer), "CreateRenderPipelines",
        [typeof(ShaderStages), typeof(ShaderStages), typeof(ShaderStages), typeof(bool)])
        ?? throw new MissingMethodException("PlanetRenderer.CreateRenderPipelines(ShaderStages, ShaderStages, ShaderStages, bool)");

    public static TerrainPipelines ReadPipelines(PlanetRenderer planet)
    {
        var result = new TerrainPipelines();
        for (int i = 0; i < PipelineFields.Length; i++) result[i] = PipelineFields[i](planet);
        return result;
    }

    public static void WritePipelines(PlanetRenderer planet, in TerrainPipelines pipelines)
    {
        for (int i = 0; i < PipelineFields.Length; i++) PipelineFields[i](planet) = pipelines[i];
    }
}

/// <summary>The planet renderer's terrain pipeline handles, in <see cref="FieldNames"/> order.</summary>
internal struct TerrainPipelines
{
    public static readonly string[] FieldNames =
        ["_solid", "_wire", "_solidEqual", "_prePass", "_solidTess", "_wireTess", "_solidTessEqual", "_prePassTess",
         "_shadowPrePass", "_shadowPrePassTess"];
    public const int Count = 10;
    public VkPipeline Solid, Wire, SolidEqual, PrePassPipeline, SolidTess, WireTess, SolidTessEqual, PrePassTessPipeline,
        ShadowPrePassPipeline, ShadowPrePassTessPipeline;

    public VkPipeline this[int index]
    {
        readonly get => index switch
        {
            0 => Solid, 1 => Wire, 2 => SolidEqual, 3 => PrePassPipeline,
            4 => SolidTess, 5 => WireTess, 6 => SolidTessEqual, 7 => PrePassTessPipeline,
            8 => ShadowPrePassPipeline, 9 => ShadowPrePassTessPipeline,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        set
        {
            switch (index)
            {
                case 0: Solid = value; break; case 1: Wire = value; break;
                case 2: SolidEqual = value; break; case 3: PrePassPipeline = value; break;
                case 4: SolidTess = value; break; case 5: WireTess = value; break;
                case 6: SolidTessEqual = value; break; case 7: PrePassTessPipeline = value; break;
                case 8: ShadowPrePassPipeline = value; break; case 9: ShadowPrePassTessPipeline = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
        }
    }

    /// <summary>The native forward fields with this set's forward pipelines; depth and shadow pre-pass pipelines stay native.</summary>
    public readonly TerrainPipelines WithForward(in TerrainPipelines forward) => this with
    {
        Solid = forward.Solid, Wire = forward.Wire, SolidEqual = forward.SolidEqual,
        SolidTess = forward.SolidTess, WireTess = forward.WireTess, SolidTessEqual = forward.SolidTessEqual
    };
}
