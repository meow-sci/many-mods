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
        layout(location = 6) in vec4 disturbance;
        layout(location = 0) flat out vec4 centre;
        layout(location = 1) flat out vec4 right;
        layout(location = 2) flat out vec4 forward;
        layout(location = 3) flat out vec4 normal;
        layout(location = 4) flat out vec4 pattern;
        layout(location = 5) flat out vec4 motion;

        void main()
        {
            centre = centreStrength;
            right = rightWidth;
            forward = forwardLength;
            normal = normalDepth;
            pattern = tread;
            motion = vec4(smoothstep(.11, .85, disturbance.xy),
                sign(disturbance.z) * smoothstep(.06, .65, abs(disturbance.z)), disturbance.w);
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
        layout(location = 4) flat in vec4 pattern; // wear tile, phase, overlap metres, legacy smear
        layout(location = 5) flat in vec4 motion; // drive, braking, sideways, stationary pit
        layout(location = 0) out vec4 outColor;
        layout(early_fragment_tests) in;

        // Five 256 x 1024 cells. Vary the crop within the selected tile and leave
        // enough room for the samples towards the sun, including past the joins.
        vec4 tread(vec2 q, float scale, float lod)
        {
            // Stretch the granular bed into streaks under a dragged tire.
            q.y *= 1.0 - .78 * motion.y;
            q.y += motion.z * q.x * .37;
            vec2 uv = vec2(q.x + .5, .5 + q.y * scale + .115 * (pattern.y - .5));
            vec2 inset = exp2(ceil(lod)) * vec2(.5/256.0, .5/1024.0);
            uv = clamp(uv, inset, 1.0 - inset);
            uv.x = (pattern.x + uv.x) / 5.0;
            return textureLod(TEXTURE_SAMPLER(atlas, 0), uv, lod);
        }

        // Raised grains and the displaced crest are part of the same height
        // field as the depression, so both faces respond to the actual sun.
        float elevation(vec2 q, vec4 mask, float detail)
        {
            float loose = mask.b - .5;
            float drag = max(motion.y, abs(motion.z));
            float churn = motion.x;
            float x = abs(q.x + (.044 + .023 * churn) * loose);
            if (motion.w > .0) x = length(vec2(q.x, q.y * .8)) + .067 * loose;
            float bed = 1.0 - smoothstep(.288, .409, x);
            float lip = 1.0 - smoothstep(.0, .073, abs(x - .410));
            float erase = max(pattern.w, max(.68 * churn, drag));
            float cut = mix(.23, mask.r, detail * (1.0 - .85 * erase));
            float raised = (.018 + .013 * churn + .024 * max(0.0, sign(q.x) * motion.z)) * lip * mask.g;
            float floorDepth = .058 * mix(.35, 1.0, mask.g) + .062 * cut * mask.g;
            float debris = .047 * mask.a * (1.0 + .66 * churn - .58 * drag);
            float grains = (.009 + .022 * churn + .016 * drag) * loose;
            float dig = churn * (.055 + .025 * mask.g) + .027 * drag;
            float pit = motion.w * .038 * (1.0 - smoothstep(.0, .38, x));
            return raised - bed * (floorDepth + dig + pit)
                + (debris + grains) * (1.0 - smoothstep(.407, .48, x)) * detail;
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
            // Reserve the full rolling crop from the first centimetres. Moving
            // the leading edge must not slide the grains under a stationary eye.
            float span = motion.w > .0 ? forward.w : max(forward.w, clamp(right.w * 2.4, .30, .95));
            vec2 q = vec2(dot(rel, right.xyz), along - .5 * span) / right.w;
            float scale = min(.25, .75 * right.w / span);
            vec2 footprint = fwidth(q);
            float pixel = max(footprint.x, footprint.y);
            float texels = max(256.0 * footprint.x, 1024.0 * scale * footprint.y);
            float lod = clamp(log2(max(1.0, texels)), 0.0, 5.0);
            float detail = 1.0 - smoothstep(10.0, 40.0, texels);
            float endDist = min(along, forward.w - along);
            if (!(depth > 0.0 && abs(q.x) < .5 && endDist > -pattern.z && height < 1.0 && facing > .52)) discard;

            float coverage = centre.w * smoothstep(-pattern.z, pattern.z, endDist)
                * (1.0 - smoothstep(.60, 1.0, height)) * smoothstep(.52, .83, facing)
                * (1.0 - smoothstep(.35, 1.0, footprint.x));
            vec4 mask = tread(q, scale, lod);
            float h = elevation(q, mask, detail);
            // Retain the cavity shadow as the tread filters down to a few pixels.
            float value = clamp(1.0 + 5.65 * h, .17, 1.84);
            float relief = 1.0 - smoothstep(.065, .28, pixel);
            if (relief > 0.0)
            {
                // As in One Small Step, offset only nearby relief. Keep the strip end blend
                // anchored to the original point so neighbouring segments still meet.
                if (pixel < .05)
                {
                    vec3 eye = -normalize(p);
                    vec2 ray = vec2(dot(eye,right.xyz), dot(eye,forward.xyz));
                    // Filter out small clods before shifting the eye ray to avoid folding thin crests.
                    float bedHeight = sampleHeight(q, scale, max(lod, 3.0), detail);
                    q += ray * (.32 * bedHeight / max(.72, dot(eye,normal.xyz))) * (1.0 - smoothstep(.01,.05,pixel));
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
                // Resolve the sunward face of individual aggregates only while
                // there are enough pixels across one to see it.
                if (pixel < .023)
                {
                    float r = max(.006, .8 * pixel);
                    float l = sampleHeight(q + r * light, scale, lod, detail);
                    float d = sampleHeight(q - r * light, scale, lod, detail);
                    float fine = (d - l) / (2.0 * r);
                    slope = mix(slope, clamp(fine, -1.65, 1.65), .46 * (1.0 - smoothstep(.004, .023, pixel)));
                }
                float a = sampleHeight(q + .095 * light, scale, lod, detail) - .095 * rise;
                float b = sampleHeight(q + .24 * light, scale, lod, detail) - .24 * rise;
                float shadow = smoothstep(.0, .045, max(a,b) - h);
                float facingSun = smoothstep(.0, .22, rise);
                float roughness = (mask.b - .5) * smoothstep(.0, .026, abs(h));
                // Small hollows between crumbs stay occluded even at high sun.
                float cavity = smoothstep(.0, .024, .5 * (nearSun + away) - h);
                float lit = 1.0 + 5.25 * h + .33 * roughness - .115 * cavity
                    + ((.98 - .21 * motion.x) * slope - .58 * shadow) * facingSun;
                value = mix(value, clamp(lit, .17, 1.84), relief);
            }
            if (motion.w > .0)
                coverage *= 1.0 - smoothstep(.42, .50, length(vec2(q.x, q.y * right.w / forward.w)) + .045 * (mask.b - .5));
            coverage *= 1.0 - smoothstep(.45, .50, abs(dot(rel,right.xyz)) / right.w);
            outColor = vec4(vec3(value * coverage), coverage);
        }
        """;
}
