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

    // Use the existing lit terrain colour as the base. The blend multiplies it by (1 - alpha).
    // The tread is periodic in metres and is filtered with derivatives, including at long camera distances.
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

        void main()
        {
            ivec2 size = textureSize(sceneDepth, 0);
            float depth = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).r;
            vec2 ndc = (gl_FragCoord.xy / vec2(size)) * 2.0 - 1.0;
            vec4 v = global.camera.inverseProjection * vec4(ndc, depth, 1.0);
            vec3 p = (global.camera.inverseView * vec4(v.xyz / v.w, 1.0)).xyz;
            vec3 n = normalize(cross(dFdx(p), dFdy(p)));
            if (dot(n, p) > 0.0) n = -n;

            vec3 rel = p - centre.xyz;
            float across = 2.0 * dot(rel, right.xyz) / right.w;
            float along = dot(rel, forward.xyz) + 0.5 * forward.w;
            float height = abs(dot(rel, normal.xyz));
            float facing = dot(n, normal.xyz);

            // Angled, alternating lugs and a narrow centre groove. Slip compresses/smears the pattern.
            float phase = pattern.y + along / pattern.x;
            float chevron = phase - abs(across) * 0.42 + (across < 0.0 ? 0.12 : 0.0);
            float aa = clamp(fwidth(chevron), 0.025, 0.49);
            float tooth = smoothstep(0.12 - aa, 0.12 + aa, fract(chevron))
                        * (1.0 - smoothstep(0.72 - aa, 0.72 + aa, fract(chevron)));
            tooth = mix(tooth, 0.60, smoothstep(0.18, 0.48, aa));
            float rib = smoothstep(0.045, 0.18, abs(across));
            float imprint = mix(0.40 + 0.60 * tooth * rib, 0.80, pattern.w * 0.65);
            // A subtle irregularity within the repeating tread, continuous at the strip joins.
            imprint *= 0.94 + 0.06 * sin(phase * 6.283185 + 6.0 * across);

            float edge = 1.0 - smoothstep(0.70, 1.0, abs(across));
            float ends = smoothstep(-pattern.z, pattern.z, min(along, forward.w - along));
            float depthFade = 1.0 - smoothstep(normal.w * 0.6, normal.w, height);
            if (!(depth > 0.0 && abs(across) < 1.0 && abs(along - forward.w * 0.5) <= forward.w * 0.5 + pattern.z
                && height <= normal.w && facing > 0.52)) discard;
            float shade = centre.w * imprint * edge * ends * depthFade * smoothstep(0.52, 0.83, facing);
            outColor = vec4(0.0, 0.0, 0.0, shade);
        }
        """;
}
