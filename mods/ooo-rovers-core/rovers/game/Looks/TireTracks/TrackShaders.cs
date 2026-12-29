namespace MeowSci.OutOfOptions.Rovers;

internal static class TrackShaders
{
    internal const string Vertex = """
        #version 450
        #include "Common/Camera.glsl"

        layout(location = 0) in vec3 cube;
        layout(location = 1) in vec4 centreStrength;
        layout(location = 2) in vec4 rightWidth;
        layout(location = 3) in vec4 forwardLength;
        layout(location = 4) in vec4 normalDepth;
        layout(location = 5) in vec4 tread;
        layout(location = 0) flat out vec4 centre;
        layout(location = 1) flat out vec4 right;
        layout(location = 2) flat out vec4 forward;
        layout(location = 3) flat out vec4 normal;
        layout(location = 4) flat out vec4 pattern;

        void main()
        {
            centre = centreStrength;
            right = rightWidth;
            forward = forwardLength;
            normal = normalDepth;
            pattern = tread;
            vec3 ego = centre.xyz + right.xyz * (cube.x * right.w)
                + forward.xyz * (cube.y * (forward.w + 2.0 * pattern.z))
                + normal.xyz * (cube.z * 2.0 * normal.w);
            gl_Position = global.camera.viewProjection * vec4(ego, 1.0);
        }
        """;

    // Scale the lit scene by mix(1, value, coverage), preserving its native soil colour and texture.
    internal const string Fragment = """
        #version 450
        #include "Common/Camera.glsl"

        #define SET_TEXTURE 2
        #include "Common/TextureSet.glsl"
        layout(push_constant) uniform TreadAtlas { uint atlas; };
        layout(set = 1, binding = 0) uniform sampler2D sceneDepth;
        layout(location = 0) flat in vec4 centre;
        layout(location = 1) flat in vec4 right;
        layout(location = 2) flat in vec4 forward;
        layout(location = 3) flat in vec4 normal;
        layout(location = 4) flat in vec4 pattern; // wear tile, phase, overlap metres, slip
        layout(location = 0) out vec4 outColor;
        layout(early_fragment_tests) in;

        // Five 128 x 512 cells. Vary the crop within the selected tile and leave
        // enough room for the samples towards the sun, including past the joins.
        vec3 tread(vec2 q, float scale, float lod)
        {
            vec2 uv = vec2(q.x + .5, .5 + q.y * scale + .115 * (pattern.y - .5));
            vec2 inset = exp2(ceil(lod)) * vec2(.5/128.0, .5/512.0);
            uv = clamp(uv, inset, 1.0 - inset);
            uv.x = (pattern.x + uv.x) / 5.0;
            return textureLod(TEXTURE_SAMPLER(atlas, 0), uv, lod).rgb;
        }

        // Red cuts short bars into the bed. Green softens the bed and rim where
        // soil has crumbled. Blue varies the wall position and loose surface grain.
        float elevation(vec2 q, vec3 mask, float detail)
        {
            float x = abs(q.x + .033 * (mask.b - .5));
            float bed = 1.0 - smoothstep(.288, .409, x);
            float lip = 1.0 - smoothstep(.0, .073, abs(x - .410));
            float cut = mix(.23, mask.r, detail * (1.0 - .85 * pattern.w));
            // A deeper continuous floor remains visible even between worn tread bars.
            return .023 * lip * (.8 + cut) * mask.g - bed * (.058 * mix(.35, 1.0, mask.g) + .062 * cut * mask.g);
        }

        float sampleHeight(vec2 q, float scale, float lod, float detail)
        {
            return elevation(q, tread(q, scale, lod), detail);
        }

        void main()
        {
            float depth = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).r;
            vec2 ndc = gl_FragCoord.xy * 2.0 / vec2(textureSize(sceneDepth, 0)) - 1.0;
            vec4 v = global.camera.inverseProjection * vec4(ndc, depth, 1.0);
            vec3 p = (global.camera.inverseView * vec4(v.xyz / v.w, 1.0)).xyz;
            vec3 n = normalize(cross(dFdx(p), dFdy(p)));
            if (dot(n, p) > 0.0) n = -n;

            vec3 rel = p - centre.xyz;
            float along = dot(rel, forward.xyz) + .5 * forward.w;
            float height = abs(dot(rel, normal.xyz)) / normal.w;
            float facing = dot(n, normal.xyz);
            vec2 q = vec2(dot(rel, right.xyz), along - .5 * forward.w) / right.w;
            float scale = min(.25, .75 * right.w / forward.w);
            vec2 footprint = fwidth(q);
            float pixel = max(footprint.x, footprint.y);
            float texels = max(128.0 * footprint.x, 512.0 * scale * footprint.y);
            float lod = clamp(log2(max(1.0, texels)), 0.0, 4.0);
            float detail = 1.0 - smoothstep(5.0, 20.0, texels);
            float endDist = min(along, forward.w - along);
            if (!(depth > 0.0 && abs(q.x) < .5 && endDist > -pattern.z && height < 1.0 && facing > .52)) discard;

            float coverage = centre.w * smoothstep(-pattern.z, pattern.z, endDist)
                * (1.0 - smoothstep(.60, 1.0, height)) * smoothstep(.52, .83, facing)
                * (1.0 - smoothstep(.35, 1.0, footprint.x));
            vec3 mask = tread(q, scale, lod);
            float h = elevation(q, mask, detail);
            // Retain the cavity shadow as the tread filters down to a few pixels.
            float value = 1.0 + 5.65 * h;
            float relief = 1.0 - smoothstep(.065, .28, pixel);
            if (relief > 0.0)
            {
                // As in One Small Step, offset only nearby relief. Keep the strip end blend
                // anchored to the original point so neighbouring segments still meet.
                if (pixel < .05)
                {
                    vec3 eye = -normalize(p);
                    vec2 ray = vec2(dot(eye,right.xyz), dot(eye,forward.xyz));
                    q += ray * (.40 * h / max(.72, dot(eye,normal.xyz))) * (1.0 - smoothstep(.01,.05,pixel));
                    mask = tread(q, scale, lod);
                    h = elevation(q, mask, detail);
                }
                vec3 sun = normalize(global.lighting.sunPosition.xyz - p);
                vec2 light = vec2(dot(sun,right.xyz),dot(sun,forward.xyz));
                float rise = max(0.0, dot(sun,normal.xyz));
                // Directional derivative of the bed towards the sun. A higher wall in
                // that direction darkens the slope and can also hide the sun from the floor.
                float radius = max(.024, .65 * pixel);
                float nearSun = sampleHeight(q + radius * light, scale, lod, detail);
                float away = sampleHeight(q - radius * light, scale, lod, detail);
                float slope = (away - nearSun) / (2.0 * radius);
                float a = sampleHeight(q + .095 * light, scale, lod, detail) - .095 * rise;
                float b = sampleHeight(q + .24 * light, scale, lod, detail) - .24 * rise;
                float shadow = smoothstep(.0, .045, max(a,b) - h);
                float facingSun = smoothstep(.0, .22, rise);
                float roughness = (mask.b - .5) * smoothstep(.0, .026, abs(h));
                float lit = 1.0 + 5.25 * h + .29 * roughness + (.98 * slope - .58 * shadow) * facingSun;
                value = mix(value, clamp(lit, .17, 1.84), relief);
            }
            coverage *= 1.0 - smoothstep(.45, .50, abs(dot(rel,right.xyz)) / right.w);
            outColor = vec4(vec3(value * coverage), coverage);
        }
        """;
}
