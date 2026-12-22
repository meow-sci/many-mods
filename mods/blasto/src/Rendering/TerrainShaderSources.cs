using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Blasto.Rendering;

/// <summary>
/// The GLSL behind the shader modules that mods compile from text, by module handle. A mod may put such a module in
/// the terrain's stages in place of the file's (EarthStream does with its spliced Planet.frag). A module cannot be turned
/// back into GLSL, so this is how Blasto adds its marks to the shader the game draws with rather than to the file.
/// </summary>
internal sealed class TerrainShaderSources
{
    private readonly Dictionary<nint, (string Source, string Name)> _byModule = new();
    private readonly object _gate = new(); // shaders may be compiled on loading threads

    public void Remember(nint module, ReadOnlySpan<byte> source, ReadOnlySpan<byte> name)
    {
        var entry = (Encoding.UTF8.GetString(source), Encoding.UTF8.GetString(name.TrimEnd((byte)0)));
        lock (_gate) _byModule[module] = entry;
    }

    public bool TryGet(nint module, [MaybeNullWhen(false)] out (string Source, string Name) entry)
    {
        lock (_gate) return _byModule.TryGetValue(module, out entry);
    }

    public void Clear() { lock (_gate) _byModule.Clear(); }
}
