using System.Text;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;
using RenderCore;
using RenderCore.Pipelines;
using RenderCore.Shaders;

namespace Stargato;

// KSA 6121's model passes use the same instance layout. Add one interpolated
// distance after skinning (including fur displacement) and reject the same
// samples in the depth, lighting and transparent passes. No device feature
// for user clip planes is required. Never write to the game's shader files.
internal static class ClipShaders
{
    private static readonly HashSet<string> Patched = [];
    private static bool _failed;
    internal static bool Ready => !_failed && Patched.Count == 8;

    internal static void Install(Harmony harmony)
    {
        foreach (var type in new[] { typeof(SuperMeshRenderSystem), typeof(CharacterRenderResources) })
            harmony.Patch(AccessTools.DeclaredMethod(type, "SetShaders"),
                postfix: new HarmonyMethod(typeof(ClipShaders), nameof(AfterShaders)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CharacterRenderResources), "SetShadersWithCustomOptions"),
            postfix: new HarmonyMethod(typeof(ClipShaders), nameof(AfterShaders)));
    }

    private static void AfterShaders(SimpleGraphicsPipeline pipelineWrapper, ReadOnlySpan<string> shaderNames)
    {
        if (_failed || shaderNames.Length != 2 ||
            shaderNames[0] is not ("ModelVert" or "ModelSkinnedVert" or "FurSkinnedVert") ||
            shaderNames[1] is not ("ModelPbrFrag" or "ModelNormalFrag" or "ModelTranslucentFrag" or "FurFrag" or "FurNormalFrag")) return;
        try
        {
            var device = pipelineWrapper.Device;
            using var options = pipelineWrapper.CompileOptions?.Clone() ?? ShaderModuleUtils.CloneDefaultCompileOptions();
            ShaderCompilerResolve.SetIncludeCallback(options);
            VkShaderModule Compile(string name, bool vertex)
            {
                var reference = ModLibrary.Get<ShaderReference>(name);
                string code = File.ReadAllText(reference.ModPath);
                const string main = "void main()";
                const string transform = "mat4 transform = inInstanceTransform;";
                if (!code.Contains(main) || (vertex && !code.Contains(transform)))
                    throw new InvalidOperationException($"Unexpected shader layout in {name}.");
                code = code.Replace(main, "void stargatoOriginal()");
                if (vertex)
                {
                    code = code.Replace(transform, transform + """

                            if (transform[0].w > 2.0) {
                                transform[0].w = transform[1].w = transform[2].w = 0.0;
                                transform[3].w = 1.0;
                            }
                        """) + """

                        layout(location = 3) out float stargatoDepth;
                        void main() {
                            stargatoOriginal();
                            vec4 plane = transpose(inInstanceTransform)[3];
                            bool sliced = plane.x > 2.0;
                            plane.x -= 4.0;
                            stargatoDepth = sliced ? dot(plane, vec4(outWorldPosV.xyz, 1.0)) : 1.0;
                        }
                        """;
                }
                else code += """

                    layout(location = 3) in float stargatoDepth;
                    void main() {
                        if (stargatoDepth < 0.0) discard;
                        stargatoOriginal();
                    }
                    """;
                return ShaderModuleUtils.FromString(device, Encoding.UTF8.GetBytes(code), reference.Stage,
                    options, Encoding.UTF8.GetBytes(reference.ModPath));
            }

            // Compile both stages before replacing either. SimpleShaderStages owns
            // their lifetime, including disposal during graphics settings changes.
            var vert = Compile(shaderNames[0], true);
            VkShaderModule frag;
            try { frag = Compile(shaderNames[1], false); }
            catch { device.DestroyShaderModule(vert, null); throw; }
            pipelineWrapper.SetShader(device, vert, VkShaderStageFlags.VertexBit);
            pipelineWrapper.SetShader(device, frag, VkShaderStageFlags.FragmentBit);
            Patched.Add(shaderNames[0]);
            Patched.Add(shaderNames[1]);
        }
        catch (Exception ex)
        {
            _failed = true;
            Console.WriteLine($"[stargato] Slice shaders unavailable: {ex}");
        }
    }
}
