#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent;
} gate;
layout(location = 0) out vec2 local;
layout(location = 1) out vec4 clip;

void main() {
    vec2 corner = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1) * 2.0 - 1.0;
    local = corner * (gate.extent.xy + 0.042);
    clip = gate.mvp * vec4(local, 0, 1);
    gl_Position = clip;
}
