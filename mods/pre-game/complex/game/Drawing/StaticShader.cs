using System;
using System.IO;
using System.Text;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;
using RenderCore;
using RenderCore.Shaders;

namespace MeowSci.PreGame.Complex.Drawing;

/// <summary>
/// Glow and glass for static objects (docs/complex/integration.md, "Drawing", "Glass and glow"). The game's
/// <c>StaticObject.frag</c> receives an emissive map but draws none, and its alpha is the alpha map alone, so glass is a
/// flat grey veil. At install the shader's text is read and changed at two anchors, where lighting starts and the line
/// that writes the colour:
/// <list type="bullet">
/// <item>emission, as the part shaders add it (<c>gammaToLinear(rgb * EMISSIVE_MULTIPLIER)</c>), scaled by a night
/// factor from the sun's height over the fragment's horizon; the emissive map's alpha says when: 1 (or no alpha) always
/// (screens, signs), 0 only after dusk (lamps);</item>
/// <item>glass: a material with an alpha map (so in the Blended bucket) that also names a <c>ThinFilm</c> map (which
/// static objects otherwise ignore; the glass names its alpha map again). Where the map is not a hole, alpha becomes a
/// Schlick Fresnel curve over the map (more opaque at grazing angles); the pane's albedo is scaled by the map before
/// lighting and the colour divided by the new alpha at the end, so that after the blend the pane's own scattered light
/// is in proportion to its opacity, reflections and highlights keep full strength, and what lies behind shows
/// through. Other alpha materials (the stock pads' gravel edges) are untouched:
/// dividing their diffuse light by alpha would harden their soft edges.</item>
/// <item>glow decal: glass whose alpha map is 0 and that has an emissive map adds only its glow (lamp light pools,
/// night only, nothing by day).</item>
/// <item>cutout (leaves, grilles): a material with a <c>ThinFilm</c> map and no <c>Alpha</c> map; the ThinFilm map is
/// the cut-out mask. Without an alpha map the game puts it in the Opaque bucket (depth writes, the normal pre-pass,
/// our shadows), and the fragments under 0.5 are discarded there, in the colour pass and in the pre-pass (the pre-pass
/// shader <c>StaticObjectNormalIndirect.frag</c> is changed the same way). The mask is scaled up by the mip level
/// (1 + 0.25 per level) so that leaves do not thin away into the distance.</item>
/// </list>
/// Materials with neither (every stock pad) take exactly the old path. A prefix on
/// <c>ShaderReference.CompileVariantWithCustomOptions</c> compiles the changed text for the static object fragment
/// shader, under the original file's name so its includes resolve beside it; <c>StaticObjectRenderer.Rebuild</c> makes
/// the game build its pipelines again, at the start of the next frame's render data, with the device idle. The anchor
/// missing or the compile failing: the stock shader stays, one line in the log, the switch off.
/// </summary>
internal static class StaticShader
{
    private const string FragId = "StaticObjectFrag";
    private const string PrePassId = "StaticObjectPrePassIndirectFrag";

    // In both shaders: the line that reads the draw's material, at the start of main.
    private const string DrawAnchor = "    PerDrawData drawData = perDrawStorageBuffer.Data[inDrawIndex];";

    /// <summary>The cut-out test, inserted after the draw anchor of both shaders (and the same in SiteShadows' pass).</summary>
    internal const string Cutout = """

    // pre-game launch complex: cutout (mods/pre-game/complex/game/Drawing/StaticShader.cs)
#ifndef SAMPLE_TERRAIN
    if (drawData.alphaTextureIndex < 0 && drawData.tfiTextureIndex >= 0)
    {
        float pgLod = max(textureQueryLod(sampler2D(globalTextures[drawData.tfiTextureIndex], textureSampler), inUv).x, 0.0);
        float pgMask = texture(sampler2D(globalTextures[drawData.tfiTextureIndex], textureSampler), inUv).r;
        if (pgMask * (1.0 + 0.25 * pgLod) < 0.5) discard;
    }
#endif
""";
    private const string Anchor = "    outColor = vec4(lightColor, alpha);";

    // Inserted in place of the anchor. Names start with pg so they cannot meet the game's.
    private const string Replacement = """
    // pre-game launch complex: glow and glass (mods/pre-game/complex/game/Drawing/StaticShader.cs)
#ifndef SAMPLE_TERRAIN
    vec3 pgGlow = vec3(0.0);
    if (drawData.emissiveTextureIndex >= 0)
    {
        vec4 pgEmissive = texture(sampler2D(globalTextures[drawData.emissiveTextureIndex], textureSampler), inUv);
        float pgSunHeight = dot(normalize(inWorldPosition - planetPos()), L);
        float pgNight = 1.0 - smoothstep(-0.06, 0.10, pgSunHeight);
        pgGlow = gammaToLinear(pgEmissive.rgb * EMISSIVE_MULTIPLIER) * mix(pgNight, 1.0, pgEmissive.a);
        lightColor += pgGlow;
    }
    if (pgGlassAlpha > 0.004)
    {
        float pgFresnel = 0.04 + 0.96 * pow(1.0 - dotNV, 5.0);
        float pgAlpha = clamp(alpha + (1.0 - alpha) * pgFresnel, 0.004, 1.0);
        lightColor /= pgAlpha;
        alpha = pgAlpha;
    }
    else if (pgGlassAlpha >= 0.0 && drawData.emissiveTextureIndex >= 0)
    {
        // a glow decal: glass whose alpha map is 0 and that glows; only its glow is added to what lies behind
        alpha = 0.004;
        lightColor = pgGlow / alpha;
    }
#endif
    outColor = vec4(lightColor, alpha);
""";

    // Inserted before the second anchor, where the surface is known and lighting starts: glass scatters light in
    // proportion to its opacity, so its albedo is scaled by the alpha map before any light is summed. F0 (0.04 for
    // a dielectric) is computed after and is unchanged, so reflections stay whole.
    private const string LightAnchor = "    vec3 V = normalize(-inWorldPosition);";
    private const string Glass = """
    // pre-game launch complex: glass (mods/pre-game/complex/game/Drawing/StaticShader.cs)
    float pgGlassAlpha = -1.0;
#ifndef SAMPLE_TERRAIN
    if (drawData.alphaTextureIndex >= 0 && drawData.tfiTextureIndex >= 0)
    {
        pgGlassAlpha = texture(sampler2D(globalTextures[drawData.alphaTextureIndex], textureSampler), inUv).r;
        sampledColor *= pgGlassAlpha;
    }
#endif

""";

    private static byte[]? _text;
    private static byte[]? _name;
    private static byte[]? _preText;
    private static byte[]? _preName;
    private static bool _installed;
    private static bool _applied;

    /// <summary>Why the shader change is off, or null.</summary>
    internal static string? Problem { get; private set; }

    /// <summary>Whether the pipelines the game uses now were built with our text.</summary>
    internal static bool Active => _applied;

    internal static int Rebuilds { get; private set; }

    internal static bool Installed => _installed;

    internal static void Install(Harmony harmony)
    {
        try
        {
            var reference = ModLibrary.Get<ShaderReference>(FragId) ?? throw new InvalidOperationException($"no shader {FragId}");
            string path = reference.ModPath;
            string text = File.ReadAllText(path);
            int at = text.IndexOf(Anchor, StringComparison.Ordinal);
            if (at < 0 || text.IndexOf(Anchor, at + 1, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("the line that writes the colour is not there once; the game's shader changed");
            foreach (string needed in new[] { "emissiveTextureIndex", "alphaTextureIndex", "tfiTextureIndex", "Common/Lighting.glsl", "vec3 planetPos()", "float dotNV", "vec3 L =" })
                if (!text.Contains(needed, StringComparison.Ordinal))
                    throw new InvalidOperationException($"'{needed}' is gone from the game's shader");
            int light = text.IndexOf(LightAnchor, StringComparison.Ordinal);
            if (light < 0 || light > at || text.IndexOf(LightAnchor, light + 1, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("the line where lighting starts is not there once before the colour; the game's shader changed");
            text = text.Substring(0, at) + Replacement.Replace("\r\n", "\n") + text.Substring(at + Anchor.Length);
            text = text.Substring(0, light) + Glass.Replace("\r\n", "\n") + text.Substring(light);
            text = AfterDrawAnchor(text, "the colour shader");
            text = WithoutPlanet(text);
            _text = Encoding.UTF8.GetBytes(text);
            _name = Encoding.UTF8.GetBytes(path);

            var pre = ModLibrary.Get<ShaderReference>(PrePassId) ?? throw new InvalidOperationException($"no shader {PrePassId}");
            string prePath = pre.ModPath;
            string preText = File.ReadAllText(prePath);
            foreach (string needed in new[] { "tfiTextureIndex", "alphaTextureIndex", "uniform sampler textureSampler", "in vec2 inUv", "Common/TextureSet.glsl" })
                if (!preText.Contains(needed, StringComparison.Ordinal))
                    throw new InvalidOperationException($"'{needed}' is gone from the game's pre-pass shader");
            _preText = Encoding.UTF8.GetBytes(AfterDrawAnchor(preText, "the pre-pass shader"));
            _preName = Encoding.UTF8.GetBytes(prePath);
            var target = AccessTools.Method(typeof(ShaderReference), nameof(ShaderReference.CompileVariantWithCustomOptions), [typeof(CompileOptions)])
                ?? throw new MissingMethodException("ShaderReference.CompileVariantWithCustomOptions(CompileOptions) is gone");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(StaticShader), nameof(BeforeCompile)));
            _installed = true;
            RebuildPending = true;
        }
        catch (Exception ex)
        {
            Fail("not installed: " + ex.Message);
        }
    }

    /// <summary>
    /// In the vehicle editor's VAB (Editor/VabRoom.cs) there is no planet: the sun's path through the air and the terrain's
    /// shadow map have nothing to read and turn every static object black. Without a planet (radius under 1 km) both count as
    /// clear. Left as the game's when a line is not found.
    /// </summary>
    private static string WithoutPlanet(string text)
    {
        const string NoPlanet = "global.lighting.planetRadius < 1000.0";
        foreach (var (from, to) in new[]
        {
            ("global.lighting.sunColor.rgb * SunTransmittance(L)", $"global.lighting.sunColor.rgb * ({NoPlanet} ? vec3(1.0) : SunTransmittance(L))"),
            ("getSunShadowFiltered(terrainShadowUbo, inWorldPosition, geometricNormal)",
                $"({NoPlanet} ? 1.0 : getSunShadowFiltered(terrainShadowUbo, inWorldPosition, geometricNormal))"),
        })
        {
            int at = text.IndexOf(from, StringComparison.Ordinal);
            if (at >= 0 && text.IndexOf(from, at + 1, StringComparison.Ordinal) < 0) text = text.Substring(0, at) + to + text.Substring(at + from.Length);
        }
        return text;
    }

    private static string AfterDrawAnchor(string text, string which)
    {
        int at = text.IndexOf(DrawAnchor, StringComparison.Ordinal);
        if (at < 0 || text.IndexOf(DrawAnchor, at + 1, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException($"the line that reads the draw's material is not there once in {which}; the game's shader changed");
        at += DrawAnchor.Length;
        return text.Substring(0, at) + Cutout.Replace("\r\n", "\n") + text.Substring(at);
    }

    /// <summary>Set when the switch changes: the next frame rebuilds the game's static object pipelines.</summary>
    internal static bool RebuildPending { get; set; }

    /// <summary>Called at the start of the frame's render data (SiteRenderer's postfix): rebuilds if asked.</summary>
    internal static void ApplyPending()
    {
        if (!RebuildPending) return;
        RebuildPending = false;
        if (!_installed) return;
        if (StaticObjectRenderer.Pipeline.IsNull()) return;  // not built yet: the game's own build takes our text
        try
        {
            Program.GetRenderer().Device.WaitIdle();
            StaticObjectRenderer.Rebuild();
            Rebuilds++;
        }
        catch (Exception ex)
        {
            Fail("rebuild failed: " + ex.Message);
        }
    }

    private static bool BeforeCompile(ShaderReference __instance, CompileOptions options, ref VkShaderModule? __result)
    {
        bool colour = __instance.Id == FragId;
        if (!colour && __instance.Id != PrePassId) return true;
        bool want = _installed && ComplexOptions.Shader && _text != null && _preText != null;
        if (!want)
        {
            _applied = false;
            return true;
        }
        try
        {
            var device = Program.GetRenderer().Device;
            ShaderCompilerResolve.SetIncludeCallback(options);
            __result = colour
                ? ShaderModuleUtils.FromString(device, _text!, VkShaderStageFlags.FragmentBit, options, _name)
                : ShaderModuleUtils.FromString(device, _preText!, VkShaderStageFlags.FragmentBit, options, _preName);
            if (colour) _applied = true;
            return false;
        }
        catch (Exception ex)
        {
            Fail("compile failed, the game's shader stays: " + ex.Message);
            _applied = false;
            return true;
        }
    }

    private static void Fail(string message)
    {
        Problem = "glow, glass and cutout " + message;
        ComplexOptions.Shader = false;
        RebuildPending = _installed;  // the other shader may already be ours: build both stock again
        Console.WriteLine("pre-game: launch-complex: " + Problem);
    }
}
