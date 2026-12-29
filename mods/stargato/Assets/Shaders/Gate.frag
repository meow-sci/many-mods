#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent; // radii, flow direction, linked
    vec4 eye; // local eye xyz, reveal fraction
} gate;
layout(set = 0, binding = 0) uniform sampler2D destination;
layout(location = 0) in vec2 local;
layout(location = 1) in vec4 clip;
layout(location = 0) out vec4 color;

void main() {
    if (abs(local.y) >= gate.eye.w) discard;
    float edge = max(abs(local.y), abs(local.x) / (1.1 - .1 * local.y));
    float coverage = 1.0 - smoothstep(.94, 1.0, edge);
    if (gate.eye.z <= 0.0 || coverage <= .001) discard;
    vec2 screen = clip.xy / clip.w * .5 + .5;
    color = vec4(texture(destination, screen).rgb * coverage, coverage);
}
