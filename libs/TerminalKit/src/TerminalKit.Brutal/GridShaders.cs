using System.Text;
using Brutal.ShaderCApi;
using TerminalKit.Text.Native;

namespace TerminalKit.Brutal;

/// <summary>
/// The GLSL of the TerminalKit grid pipeline and its runtime compilation to SPIR-V (BRUTAL's bundled
/// shaderc). One vertex shader expands each <c>GridInstance</c> (read from a storage buffer by
/// <c>gl_InstanceIndex</c>) into a six-vertex quad; one fragment shader draws every
/// <c>GridInstanceKind</c>.
/// <para>
/// The hb-gpu fragment code (outline coverage and COLR paint) is HarfBuzz's own GLSL, included
/// textually: the shared helpers (<c>hb-gpu-fragment.glsl</c>, minus its <c>isamplerBuffer</c> atlas
/// declaration), then <c>hb-gpu-draw-fragment.glsl</c> and <c>hb-gpu-paint-fragment.glsl</c>. In
/// their place this file declares the glyph store as a storage buffer of <c>uvec2</c> texels and an
/// <c>hb_gpu_fetch</c> that unpacks one to the four signed 16-bit components hb-gpu expects. When the
/// sources are not available (the native library is missing), stubs that draw nothing take their
/// place and <see cref="HbGpuAvailable"/> is false.
/// </para>
/// <para>
/// Outlines are drawn through <c>tk_draw</c> rather than hb-gpu's <c>hb_gpu_draw</c>: the same Slug
/// coverage, but with the pixel footprint along each em axis taken as the length of that axis's
/// screen-space gradient instead of <c>fwidth</c>'s sum of absolute derivatives. The two agree on a
/// panel seen straight on; on a rotated or obliquely viewed panel <c>fwidth</c> overstates the
/// footprint (up to 2x), which widens the anti-aliasing ramp and blurs the text.
/// </para>
/// Compiled once per process; the SPIR-V is cached statically.
/// </summary>
internal static class GridShaders
{
    /// <summary>hb-gpu sources by <c>fs_gpu_shader</c> index.</summary>
    internal const int HbFragmentCommon = 0;
    internal const int HbDrawFragment = 1;
    internal const int HbPaintFragment = 2;

    private static readonly object Gate = new();
    private static byte[]? s_vertexSpirv;
    private static byte[]? s_fragmentSpirv;
    private static bool s_hbGpu;

    /// <summary>Push constants (112 bytes), shared by both stages; mirrors <see cref="GridPushConstants"/>.</summary>
    private const string PushConstantsGlsl = """
        layout(push_constant) uniform PC
        {
            mat4 transform;   // grid pixels -> clip space
            vec4 clip;        // x0, y0, x1, y1 in grid pixels
            vec4 params;      // x: brightness multiplier (linear output only)
            uvec4 info;       // x: mode bits, y: R8 atlas width, z: RGBA atlas width, w: output LUT entries
        } pc;
        """;

    internal const string VertexGlsl = "#version 450\n" + PushConstantsGlsl + """

        struct GridInstance { vec4 rect; vec4 uv; uvec4 cbdf; };
        layout(std430, set = 1, binding = 0) readonly buffer Instances { GridInstance instances[]; };

        layout(location = 0) out vec2 vUv;
        layout(location = 1) out vec2 vGrid;
        layout(location = 2) flat out uvec4 vInst;
        layout(location = 3) flat out vec4 vUvRect;
        layout(location = 4) flat out vec4 vRect;

        void main()
        {
            const vec2 corners[6] = vec2[](vec2(0, 0), vec2(1, 0), vec2(0, 1), vec2(0, 1), vec2(1, 0), vec2(1, 1));
            GridInstance g = instances[gl_InstanceIndex];
            vec2 k = corners[gl_VertexIndex];
            vec2 p = mix(g.rect.xy, g.rect.zw, k);
            vUv = mix(g.uv.xy, g.uv.zw, k);
            vGrid = p;
            vInst = g.cbdf;
            vUvRect = g.uv;
            vRect = g.rect;
            gl_Position = pc.transform * vec4(p, 0.0, 1.0);
        }
        """;

    private const string FragmentHeaderGlsl = "#version 450\n" + PushConstantsGlsl + """

        layout(std430, set = 0, binding = 0) readonly buffer MaskAtlas { uint maskTexels[]; };
        layout(std430, set = 0, binding = 1) readonly buffer ColorAtlas { uint colorTexels[]; };
        layout(std430, set = 0, binding = 2) readonly buffer HbGpuStore { uvec2 hbTexels[]; };
        layout(std430, set = 0, binding = 3) readonly buffer OutputLut { float outputLut[]; };   // display -> scene
        layout(set = 2, binding = 0) uniform sampler2D imageTexture;   // kitty image (premultiplied, mipmapped)

        // hb-gpu texels are RGBA16I: four little-endian signed 16-bit integers in 8 bytes.
        ivec4 hb_gpu_fetch(int offset)
        {
            uvec2 t = hbTexels[offset];
            return ivec4(int(t.x << 16) >> 16, int(t.x) >> 16, int(t.y << 16) >> 16, int(t.y) >> 16);
        }

        """;

    private const string HbStubGlsl = """
        // hb-gpu sources unavailable: outline and paint instances draw nothing.
        float tk_draw(vec2 renderCoord, uint glyphLoc, vec2 pixelsPerEm) { return 0.0; }
        vec4 hb_gpu_paint(vec2 renderCoord, uint glyphLoc, vec4 foreground, out float coverage) { coverage = 0.0; return vec4(0.0); }

        """;

    /// <summary>Outline coverage with a caller-supplied pixels-per-em (see the class remarks).</summary>
    private const string TkDrawGlsl = """
        float tk_draw(vec2 renderCoord, uint glyphLoc, vec2 pixelsPerEm)
        {
            return _hb_gpu_slug(renderCoord, pixelsPerEm, glyphLoc);
        }

        """;

    private const string FragmentMainGlsl = """

        layout(location = 0) in vec2 vUv;
        layout(location = 1) in vec2 vGrid;
        layout(location = 2) flat in uvec4 vInst;   // color, bg, data, flags
        layout(location = 3) flat in vec4 vUvRect;
        layout(location = 4) flat in vec4 vRect;
        layout(location = 0) out vec4 outColor;

        const uint KIND_SOLID = 0u;
        const uint KIND_MASK = 1u;
        const uint KIND_COLOR = 2u;
        const uint KIND_OUTLINE = 3u;
        const uint KIND_PAINT = 4u;
        const uint KIND_CURLY = 5u;
        const uint KIND_IMAGE = 6u;

        const uint FLAG_LINEAR_CORRECT = 16u;
        const uint FLAG_NO_CLIP = 64u;

        const uint MODE_LINEAR_OUTPUT = 1u;
        const uint MODE_BILINEAR = 2u;
        const uint MODE_OUTPUT_LUT = 4u;

        // sRGB transfer functions (exact, as Ghostty's common.glsl).
        vec3 srgbToLinear(vec3 c)
        {
            bvec3 cutoff = lessThanEqual(c, vec3(0.04045));
            vec3 higher = pow((c + vec3(0.055)) / vec3(1.055), vec3(2.4));
            return mix(higher, c / vec3(12.92), cutoff);
        }
        float srgbToLinear1(float v) { return v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4); }
        float linearToSrgb1(float v) { return v <= 0.0031308 ? v * 12.92 : pow(v, 1.0 / 2.4) * 1.055 - 0.055; }
        float luminance(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }

        // Ghostty's "linear-corrected" alpha (src/renderer/shaders/glsl/cell_text.f.glsl): blend the
        // luminances in gamma space and map the result back onto the linear bg..fg range, so text
        // keeps the weight it has on a gamma-blended canvas. Colours are linear and premultiplied.
        float linearCorrect(float a, vec3 fg, vec3 bg)
        {
            float fgL = luminance(fg);
            float bgL = luminance(bg);
            if (abs(fgL - bgL) > 0.001)
            {
                float blendL = srgbToLinear1(linearToSrgb1(fgL) * a + linearToSrgb1(bgL) * (1.0 - a));
                a = clamp((blendL - bgL) / (fgL - bgL), 0.0, 1.0);
            }
            return a;
        }

        // Scene output LUT: the scene-linear value whose post-processed (exposed, tone-mapped) display
        // value is the given display-linear one. Entries are spaced by the square root of the
        // display value; linear interpolation between them, per channel.
        float sceneFromDisplay1(float v)
        {
            float last = float(pc.info.w - 1u);
            float u = sqrt(clamp(v, 0.0, 1.0)) * last;
            float i0 = min(floor(u), last - 1.0);
            int i = int(i0);
            return mix(outputLut[i], outputLut[i + 1], u - i0);
        }

        vec3 sceneFromDisplay(vec3 c)
        {
            return vec3(sceneFromDisplay1(c.r), sceneFromDisplay1(c.g), sceneFromDisplay1(c.b));
        }

        // linearCorrect for LUT output: pick the scene-space alpha whose blend shows (after the host's
        // tone mapping) the luminance that a gamma-space blend of the two display colours would have.
        // fg and bg are display-linear (brightness applied).
        float lutCorrect(float a, vec3 fg, vec3 bg)
        {
            float fgS = luminance(sceneFromDisplay(fg));
            float bgS = luminance(sceneFromDisplay(bg));
            if (abs(fgS - bgS) > 1e-5)
            {
                float encoded = linearToSrgb1(luminance(fg)) * a + linearToSrgb1(luminance(bg)) * (1.0 - a);
                float target = sceneFromDisplay1(srgbToLinear1(encoded));
                a = clamp((target - bgS) / (fgS - bgS), 0.0, 1.0);
            }
            return a;
        }

        // Texel bounds for atlas sampling: the glyph rectangle plus its one-texel padding (which is
        // always empty), clamped to the atlas. Returns (minX, minY, maxX, maxY), inclusive.
        ivec4 glyphBounds(uint width, uint words, uint texelsPerWord)
        {
            vec2 lo = min(vUvRect.xy, vUvRect.zw);
            vec2 hi = max(vUvRect.xy, vUvRect.zw);
            int rows = int((words * texelsPerWord) / max(width, 1u));
            ivec2 mn = max(ivec2(floor(lo)) - 1, ivec2(0));
            ivec2 mx = min(ivec2(ceil(hi)), ivec2(int(width) - 1, rows - 1));
            return ivec4(mn, max(mx, mn));
        }

        float maskTexel(ivec2 p)
        {
            uint i = uint(p.y) * pc.info.y + uint(p.x);
            return float((maskTexels[i >> 2] >> ((i & 3u) * 8u)) & 0xFFu) * (1.0 / 255.0);
        }

        vec4 colorTexel(ivec2 p)
        {
            return unpackUnorm4x8(colorTexels[uint(p.y) * pc.info.z + uint(p.x)]);
        }

        float sampleMask()
        {
            ivec4 b = glyphBounds(pc.info.y, uint(maskTexels.length()), 4u);
            if ((pc.info.x & MODE_BILINEAR) == 0u)
            {
                return maskTexel(clamp(ivec2(floor(vUv)), b.xy, b.zw));
            }
            vec2 q = vUv - 0.5;
            vec2 f = fract(q);
            ivec2 p0 = clamp(ivec2(floor(q)), b.xy, b.zw);
            ivec2 p1 = clamp(ivec2(floor(q)) + 1, b.xy, b.zw);
            float t00 = maskTexel(p0);
            float t10 = maskTexel(ivec2(p1.x, p0.y));
            float t01 = maskTexel(ivec2(p0.x, p1.y));
            float t11 = maskTexel(p1);
            return mix(mix(t00, t10, f.x), mix(t01, t11, f.x), f.y);
        }

        // Premultiplied sRGB-encoded colour from the RGBA8 atlas.
        vec4 sampleColor()
        {
            ivec4 b = glyphBounds(pc.info.z, uint(colorTexels.length()), 1u);
            if ((pc.info.x & MODE_BILINEAR) == 0u)
            {
                return colorTexel(clamp(ivec2(floor(vUv)), b.xy, b.zw));
            }
            vec2 q = vUv - 0.5;
            vec2 f = fract(q);
            ivec2 p0 = clamp(ivec2(floor(q)), b.xy, b.zw);
            ivec2 p1 = clamp(ivec2(floor(q)) + 1, b.xy, b.zw);
            vec4 t00 = colorTexel(p0);
            vec4 t10 = colorTexel(ivec2(p1.x, p0.y));
            vec4 t01 = colorTexel(ivec2(p0.x, p1.y));
            vec4 t11 = colorTexel(p1);
            return mix(mix(t00, t10, f.x), mix(t01, t11, f.x), f.y);
        }

        // Curly underline: a sine stroke U0 grid pixels thick, as tall as the quad allows; the phase
        // follows the grid x so neighbouring cells join. Antialiased over one screen pixel.
        float curly(vec2 gridPerPixel)
        {
            float h = max(vRect.w - vRect.y, 1.0);
            float t = clamp(vUvRect.x, 0.5, h);
            float amp = max(0.5 * (h - t), 0.0);
            float period = max(2.0 * h, 6.0 * t);
            float w = 6.2831853 / period;
            float y = vGrid.y - 0.5 * (vRect.y + vRect.w);
            float wave = amp * sin(vGrid.x * w);
            float slope = amp * w * cos(vGrid.x * w);
            float d = abs(y - wave) / sqrt(1.0 + slope * slope);
            float aa = max(max(gridPerPixel.x, gridPerPixel.y), 1e-4);
            return clamp((0.5 * t - d) / aa + 0.5, 0.0, 1.0);
        }

        void main()
        {
            // Derivatives first, in uniform control flow (before any branch on data or discard).
            vec2 gridPerPixel = fwidth(vGrid);
            vec2 uvDx = dFdx(vUv);
            vec2 uvDy = dFdy(vUv);

            // Pixels per em for outlines (vUv is the em-space render coordinate for them): the length
            // of each em axis's screen gradient, not fwidth (see TkDrawGlsl).
            vec2 pixelsPerEm = 1.0 / max(vec2(length(vec2(uvDx.x, uvDy.x)), length(vec2(uvDx.y, uvDy.y))), vec2(1e-6));

            uint flags = vInst.w;
            uint kind = flags & 15u;
            bool linearOut = (pc.info.x & MODE_LINEAR_OUTPUT) != 0u;
            bool lutOut = linearOut && (pc.info.x & MODE_OUTPUT_LUT) != 0u && pc.info.w >= 2u;
            float brightness = pc.params.x;
            vec4 fg = unpackUnorm4x8(vInst.x);

            float clipCov = 1.0;
            if ((flags & FLAG_NO_CLIP) == 0u
                && (any(lessThan(vGrid, pc.clip.xy)) || any(greaterThan(vGrid, pc.clip.zw))))
            {
                clipCov = 0.0;
            }

            // The kind is flat per instance, so every branch below is uniform across a 2x2 quad and
            // the derivatives hb-gpu takes inside hb_gpu_draw / hb_gpu_paint are well defined.
            float cov = 0.0;
            vec4 premul = vec4(0.0);   // premultiplied, sRGB-encoded (Color, Paint and Image kinds)
            bool coverageKind = true;
            if (kind == KIND_SOLID)
            {
                cov = 1.0;
            }
            else if (kind == KIND_MASK)
            {
                cov = sampleMask();
            }
            else if (kind == KIND_OUTLINE)
            {
                cov = tk_draw(vUv, vInst.z, pixelsPerEm);
            }
            else if (kind == KIND_CURLY)
            {
                cov = curly(gridPerPixel);
            }
            else if (kind == KIND_COLOR)
            {
                coverageKind = false;
                premul = sampleColor() * fg.a;
            }
            else if (kind == KIND_IMAGE)
            {
                // Explicit gradients: the mip level and anisotropy come from the uniform-flow derivatives.
                coverageKind = false;
                premul = textureGrad(imageTexture, vUv, uvDx, uvDy) * fg.a;
            }
            else if (kind == KIND_PAINT)
            {
                coverageKind = false;
                float paintCoverage;
                premul = hb_gpu_paint(vUv, vInst.z, vec4(fg.rgb, 1.0), paintCoverage) * fg.a;
            }

            vec4 color;
            if (coverageKind && lutOut)
            {
                vec3 fgLin = srgbToLinear(fg.rgb) * brightness;
                if ((flags & FLAG_LINEAR_CORRECT) != 0u && kind != KIND_SOLID)
                {
                    vec4 bg = unpackUnorm4x8(vInst.y);
                    cov = lutCorrect(cov, fgLin * fg.a, srgbToLinear(bg.rgb) * bg.a * brightness);
                }
                color = vec4(sceneFromDisplay(fgLin) * fg.a, fg.a) * cov;
            }
            else if (coverageKind)
            {
                if (linearOut)
                {
                    vec4 c = vec4(srgbToLinear(fg.rgb) * fg.a, fg.a);
                    if ((flags & FLAG_LINEAR_CORRECT) != 0u && kind != KIND_SOLID)
                    {
                        vec4 bg = unpackUnorm4x8(vInst.y);
                        cov = linearCorrect(cov, c.rgb, srgbToLinear(bg.rgb) * bg.a);
                    }
                    color = c * cov;
                }
                else
                {
                    color = vec4(fg.rgb * fg.a, fg.a) * cov;
                }
            }
            else
            {
                if (lutOut && premul.a > 0.0)
                {
                    premul.rgb = sceneFromDisplay(srgbToLinear(premul.rgb / premul.a) * brightness) * premul.a;
                }
                else if (linearOut && premul.a > 0.0)
                {
                    premul.rgb = srgbToLinear(premul.rgb / premul.a) * premul.a;
                }
                color = premul;
            }

            color *= clipCov;
            if (linearOut && !lutOut)
            {
                color.rgb *= brightness;
            }

            if (color.a <= 0.0 && max(color.r, max(color.g, color.b)) <= 0.0)
            {
                discard;
            }

            outColor = color;
        }
        """;

    /// <summary>True when the compiled fragment shader contains the real hb-gpu code.</summary>
    internal static bool HbGpuAvailable
    {
        get
        {
            lock (Gate)
            {
                return s_hbGpu;
            }
        }
    }

    /// <summary>The SPIR-V of both stages, compiled on first use.</summary>
    internal static void GetSpirv(Func<int, string?>? hbGpuSource, out byte[] vertex, out byte[] fragment, out bool hbGpu)
    {
        lock (Gate)
        {
            if (s_vertexSpirv == null || s_fragmentSpirv == null)
            {
                string fragmentSource = BuildFragmentSource(hbGpuSource, out bool available);
                using var compiler = new ShaderCompilerScope();
                s_vertexSpirv = compiler.Compile(VertexGlsl, ShaderKind.VertexShader, "TerminalKit.Grid.vert"u8);
                s_fragmentSpirv = compiler.Compile(fragmentSource, ShaderKind.FragmentShader, "TerminalKit.Grid.frag"u8);
                s_hbGpu = available;
            }

            vertex = s_vertexSpirv;
            fragment = s_fragmentSpirv;
            hbGpu = s_hbGpu;
        }
    }

    /// <summary>
    /// The full fragment source: our header (push constants, storage buffers, <c>hb_gpu_fetch</c>),
    /// the three hb-gpu fragment sources (or stubs), then our <c>main</c>.
    /// </summary>
    internal static string BuildFragmentSource(Func<int, string?>? hbGpuSource, out bool hbGpuAvailable)
    {
        var sb = new StringBuilder(32 * 1024);
        sb.Append(FragmentHeaderGlsl);

        string? common = Fetch(hbGpuSource, HbFragmentCommon);
        string? draw = Fetch(hbGpuSource, HbDrawFragment);
        string? paint = Fetch(hbGpuSource, HbPaintFragment);
        string? strippedCommon = common == null ? null : StripAtlasDeclaration(common);
        hbGpuAvailable = strippedCommon != null && draw != null && paint != null;
        if (hbGpuAvailable)
        {
            sb.Append(strippedCommon).Append('\n');
            sb.Append(draw).Append('\n');
            sb.Append(paint).Append('\n');
            sb.Append(TkDrawGlsl);
        }
        else
        {
            sb.Append(HbStubGlsl);
        }

        sb.Append(FragmentMainGlsl);
        return sb.ToString();
    }

    /// <summary>
    /// Removes hb-gpu's own atlas declaration (the <c>#ifdef HB_GPU_ATLAS_2D ... #else uniform
    /// isamplerBuffer hb_gpu_atlas; ... #endif</c> block that defines <c>hb_gpu_fetch</c>), which a
    /// Vulkan GLSL target cannot take; our header defines <c>hb_gpu_fetch</c> instead. Null when the
    /// block is not where HarfBuzz 15.x puts it (a format change: better no outlines than a broken shader).
    /// The <c>uniform hb_gpu_atlas_width</c> mentioned in the file's header comment is only used by
    /// the 2D branch removed here.
    /// </summary>
    internal static string? StripAtlasDeclaration(string common)
    {
        const string Begin = "#ifdef HB_GPU_ATLAS_2D";
        const string End = "#endif";
        int start = common.IndexOf(Begin, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        int end = common.IndexOf(End, start, StringComparison.Ordinal);
        if (end < 0)
        {
            return null;
        }

        end += End.Length;
        string block = common.Substring(start, end - start);
        if (!block.Contains("hb_gpu_fetch", StringComparison.Ordinal) || block.IndexOf("#if", Begin.Length, StringComparison.Ordinal) >= 0)
        {
            return null;
        }

        return common.Remove(start, end - start);
    }

    private static string? Fetch(Func<int, string?>? provider, int which)
    {
        try
        {
            return provider != null ? provider(which) : FromFontStack(which);
        }
        catch (DllNotFoundException)
        {
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
    }

    private static unsafe string? FromFontStack(int which) => FontStack.Utf8(FontStack.fs_gpu_shader(which));

    /// <summary>A shaderc compiler and options for one batch of compiles.</summary>
    private readonly struct ShaderCompilerScope : IDisposable
    {
        private readonly Compiler _compiler;
        private readonly CompileOptions _options;

        public ShaderCompilerScope()
        {
            _compiler = ShaderC.CreateCompiler();
            _options = ShaderC.CreateCompilerOptions();
            _options.SetTargetEnv(TargetEnv.Vulkan, (uint)EnvVersion.Vulkan_1_0);
            _options.SetOptimizationLevel(OptimizationLevel.Performance);
        }

        public unsafe byte[] Compile(string source, ShaderKind kind, ReadOnlySpan<byte> name)
        {
            byte[] text = Encoding.UTF8.GetBytes(source);
            using CompilationResult result = _compiler.CompileIntoSpv(text, kind, name, "main"u8, _options);
            if (result.GetCompilationStatus() != CompilationStatus.Success)
            {
                throw new InvalidOperationException(
                    $"TerminalKit: {Encoding.UTF8.GetString(name)} failed to compile ({result.GetCompilationStatus()}): {result.GetErrorMessage()}");
            }

            int length = (int)result.GetLength();
            var spirv = new byte[length];
            new ReadOnlySpan<byte>(result.GetBytes(), length).CopyTo(spirv);
            return spirv;
        }

        public void Dispose()
        {
            _options.Dispose();
            _compiler.Dispose();
        }
    }
}
