#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent;
} gate;
layout(set = 0, binding = 0) uniform sampler2D destination;
layout(location = 0) in vec2 local;
layout(location = 1) in vec4 clip;
layout(location = 0) out vec4 color;

void main() {
    // Project through the eye, so the scene stays aligned at grazing angles.
    vec2 screen = clip.xy / clip.w * 0.5 + 0.5;
    vec3 scene = texture(destination, screen).rgb;
    vec2 q = abs(local) - gate.extent.xy;
    // Draw the sill inside the aperture so the terrain cannot bury all four centimetres.
    if (local.y < 0.0) q.y += 0.042;
    float d = max(q.x, q.y);
    // The chase camera can trail behind the exit after the kitten has crossed.
    if (gate.extent.z == 0.0 && d < 0.0) discard;
    vec3 tint = gate.colorTime.rgb;
    float pixel = max(fwidth(d), 0.001);
    float rim = smoothstep(-pixel, pixel, d);
    float core = 1.0 - smoothstep(0.002, 0.006 + pixel, abs(d - 0.014));
    // A moving highlight follows each long edge in opposite directions.
    float arc = 0.5 + 0.5 * cos(local.y * sign(local.x) * 5.0 - gate.colorTime.w);
    float notch = smoothstep(0.72, 0.78, abs(local.y) / gate.extent.y);
    vec3 emission = tint * (1.25 + arc * 0.65 + notch * 0.8)
                  + core * (tint * 2.5 + vec3(0.7));
    float halo = exp(-abs(d) * 34.0);
    color = vec4(mix(scene, emission, rim) + tint * halo * 0.55, 1.0);
}
