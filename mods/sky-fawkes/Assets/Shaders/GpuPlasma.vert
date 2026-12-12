#version 450

// EXPERIMENT: the box of the GPU flow, drawn without vertex input (36 vertices).

// Sync with GpuPlasma.DrawPush.
layout(push_constant) uniform DrawPush
{
    mat4 cellToClip;
    vec4 cameraCell;    // w: animation phase, cells of travel
    vec4 shock;         // w: layer thickness the shock radiance is spread over, cells
    vec4 wake;          // w: mode (0 plasma, 1 temperature slice, 2 density slice)
    vec4 tuning;        // step length in cells, most steps, streak contrast, seed
} push;

layout(set = 0, binding = 0) uniform sampler3D field;

layout(location = 0) out vec3 vCell;

void main()
{
    const int corners[36] = int[36](0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5);
    int c = corners[gl_VertexIndex];
    vCell = vec3(c & 1, (c >> 1) & 1, c >> 2) * vec3(textureSize(field, 0));
    gl_Position = push.cellToClip * vec4(vCell, 1.0);
}
