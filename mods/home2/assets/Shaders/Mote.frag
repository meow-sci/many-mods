#version 450
#extension GL_GOOGLE_include_directive : require

// HOME2 - one speck of dust: a soft dot, unless something in the scene is before it.
#include "Content/Home2/Spotlight.glsl"

layout(location = 0) in vec2 vCorner;
layout(location = 1) flat in float vLight;
layout(location = 0) out vec4 oColour;

void main()
{
    // Reversed depth: nearer is larger.
    if (texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).x > gl_FragCoord.z) discard;
    float glow = exp(-4.0 * dot(vCorner, vCorner)) - 0.018;
    oColour = vec4(Colour() * vLight * max(glow, 0.0), 0.0);
}
