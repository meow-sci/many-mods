#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - the box round one craft's gas and its trail, drawn without vertex input (36 vertices).
#include "Content/SkyFawkes/Glow.glsl"

layout(location = 0) out vec3 vCell;

void main()
{
    const int corners[36] = int[36](0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5);
    CraftDraw c = crafts[push.craft];
    int k = corners[gl_VertexIndex];
    vec3 size = vec3(c.size.xx, max(c.size.y, c.size.w + c.wake.w));
    vCell = vec3(k & 1, (k >> 1) & 1, k >> 2) * size;
    gl_Position = c.cellToClip * vec4(vCell, 1.0);
}
