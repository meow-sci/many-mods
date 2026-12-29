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

        layout(set = 1, binding = 0) uniform sampler2D sceneDepth;
        layout(location = 0) flat in vec4 centre;
        layout(location = 1) flat in vec4 right;
        layout(location = 2) flat in vec4 forward;
        layout(location = 3) flat in vec4 normal;
        layout(location = 4) flat in vec4 pattern; // period, phase, overlap metres, slip
        layout(location = 0) out vec4 outColor;
        layout(early_fragment_tests) in;

        // Periodic value noise in tread space. Wrap the lattice, not the interpolated
        // position, so the last row joins the first even at a strip boundary.
        float soil(vec2 uv, float cells)
        {
            vec2 pos = uv * cells;
            vec2 i = floor(pos);
            vec2 f = smoothstep(vec2(0), vec2(1), fract(pos));
            vec2 rows = mod(i.yy + vec2(0,1), cells);
            vec4 seed = (i.x + vec4(0,1,0,1)) * 31.7 + rows.xxyy * 73.3;
            vec4 v = fract(sin(seed) * 1345.3) - .5;
            vec2 row = mix(v.xz, v.yw, f.x);
            return mix(row.x, row.y, f.y);
        }

        // Position and elevation in tire widths. Phase is continuous across strip boundaries.
        // A compacted bed supports deeper staggered chevrons and a lip of displaced soil.
        float elevation(vec2 q, float frequency, float detail)
        {
            float x = abs(q.x);
            float bed = 1.0 - smoothstep(.315, .405, x);
            float lip = 1.0 - smoothstep(.0, .073, abs(x - .410));
            float phase = pattern.y + q.y * frequency - .76 * x + .09 * smoothstep(-.04, .04, q.x);
            float d = abs(fract(phase) - .5);
            float lug = (1.0 - smoothstep(.105, .24, d)) * smoothstep(.008, .070, x);
            float cut = mix(.30, lug, detail * (1.0 - .85 * pattern.w));
            return .021 * lip * (.7 + cut) - bed * (.031 + .060 * cut);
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
            vec2 q = vec2(dot(rel, right.xyz), along) / right.w;
            float frequency = right.w / pattern.x;
            vec2 footprint = fwidth(q);
            float pixel = max(footprint.x, footprint.y);
            float detail = 1.0 - smoothstep(.055, .30, .76 * footprint.x + frequency * footprint.y);
            float endDist = min(along, forward.w - along);
            if (!(depth > 0.0 && abs(q.x) < .5 && endDist > -pattern.z && height < 1.0 && facing > .52)) discard;

            float coverage = centre.w * smoothstep(-pattern.z, pattern.z, endDist)
                * (1.0 - smoothstep(.60, 1.0, height)) * smoothstep(.52, .83, facing)
                * (1.0 - smoothstep(.35, 1.0, footprint.x));
            // Break up the edges of the displaced soil and the lug walls, keeping
            // detail anchored to the tire and fading it before it crawls at distance.
            float grain = 0.0;
            if (pixel < .05)
            {
                vec2 uv = vec2(q.x, q.y * frequency + pattern.y);
                grain = soil(uv, 17.0) * (1.0 - smoothstep(.012, .05, pixel));
                grain += soil(uv, 73.0) * .58 * (1.0 - smoothstep(.003, .013, pixel));
                q += grain * vec2(.017 + .048 * abs(q.x), .022);
            }
            float h = elevation(q, frequency, detail);
            float value = 1.0 + 4.4 * h;
            float relief = 1.0 - smoothstep(.065, .28, pixel);
            if (relief > 0.0)
            {
                // As in One Small Step, offset only nearby relief. Keep the strip end blend
                // anchored to the original point so neighbouring segments still meet.
                if (pixel < .05)
                {
                    vec3 eye = -normalize(p);
                    vec2 ray = vec2(dot(eye,right.xyz), dot(eye,forward.xyz));
                    q += ray * (.42 * h / max(.65, dot(eye,normal.xyz))) * (1.0 - smoothstep(.01,.05,pixel));
                    h = elevation(q, frequency, detail);
                }
                vec3 sun = normalize(global.lighting.sunPosition.xyz - p);
                vec2 light = vec2(dot(sun,right.xyz),dot(sun,forward.xyz));
                float rise = max(0.0, dot(sun,normal.xyz));
                // Directional derivative of the bed towards the sun. A higher wall in
                // that direction darkens the slope and can also hide the sun from the floor.
                float radius = max(.024, .65 * pixel);
                float nearSun = elevation(q + radius * light, frequency, detail);
                float away = elevation(q - radius * light, frequency, detail);
                float slope = (away - nearSun) / (2.0 * radius);
                float a = elevation(q + .095 * light, frequency, detail) - .095 * rise;
                float b = elevation(q + .24 * light, frequency, detail) - .24 * rise;
                float shadow = smoothstep(.0, .045, max(a,b) - h);
                float facingSun = smoothstep(.0, .22, rise);
                float roughness = grain * smoothstep(.0, .026, abs(h));
                float lit = 1.0 + 4.5 * h + .29 * roughness + (1.14 * slope - .60 * shadow) * facingSun;
                value = mix(value, clamp(lit, .21, 1.94), relief);
            }
            coverage *= 1.0 - smoothstep(.45, .50, abs(dot(rel,right.xyz)) / right.w);
            outColor = vec4(vec3(value * coverage), coverage);
        }
        """;
}
