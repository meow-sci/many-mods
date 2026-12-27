#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent; // radii, flow direction, linked
    vec4 eye; // local eye xyz, reveal fraction
} gate;
layout(location = 0) out vec2 local;
layout(location = 1) out vec4 clip;

void main() {
    local = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1) * 2.0 - 1.0;
    local.x *= 1.1 - .1 * local.y;
    clip = gate.mvp * vec4(local * gate.extent.xy, 0, 1);
    gl_Position = clip;
}
