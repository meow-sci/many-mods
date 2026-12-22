using System;
using System.IO;
using System.Text;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using KSA;
using RenderCore;
using RenderCore.Shaders;

namespace Blasto.Rendering;

/// <summary>Private variants are compiled explicitly; stock ShaderReference caches are never modified.</summary>
internal static class TerrainBlastShaders
{
    [ThreadStatic] private static bool _compiling;
    /// <summary>True while this thread compiles one of Blasto's own variants.</summary>
    public static bool Compiling => _compiling;

    /// <param name="native">The module the game draws this stage with: the shader file's, or one another mod compiled in its place.</param>
    /// <param name="fromAnotherMod">Whether the variant was built on another mod's source rather than on the file.</param>
    public static VkShaderModule Compile(Device device, string id, VkShaderModule native, TerrainShaderSources sources, out bool fromAnotherMod)
    {
        var reference = ModLibrary.Get<ShaderReference>(id);
        string path = Path.GetFullPath(reference.ModPath);
        fromAnotherMod = sources.TryGet(native.VkHandle, out var other);
        if (fromAnotherMod) path = other.Name;
        string source = TerrainShaderSource.Transform(fromAnotherMod ? other.Source : File.ReadAllText(path), id);
        // Native resolver sees the original source path, preserving relative includes.
        using CompileOptions options = ShaderCompilerResolve.GetCompileOptionsWithIncludeCallback();
        _compiling = true;
        try
        {
            return ShaderModuleUtils.FromString(device, Encoding.UTF8.GetBytes(source), reference.Stage,
                options, Encoding.UTF8.GetBytes(path + "\0"));
        }
        finally { _compiling = false; }
    }

}
