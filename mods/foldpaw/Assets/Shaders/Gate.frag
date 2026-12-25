#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent; // radii, flow direction, linked
    vec4 eye;
} gate;
layout(set = 0, binding = 0) uniform sampler2D destination;
layout(location = 0) in vec2 local;
layout(location = 1) in vec4 clip;
layout(location = 0) out vec4 color;

void main() {
    // The live image ends inside the mist, leaving no rectangular corners.
    float coverage = 1.0 - smoothstep(.907, 1.0, length(local));
    if (gate.eye.z <= 0.0 || coverage <= .001) discard;
    vec2 screen = clip.xy / clip.w * .5 + .5;
    color = vec4(texture(destination, screen).rgb * coverage, coverage);
}
