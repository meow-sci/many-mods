#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - sparks: additive radiance of a comet with a bright head and of its halo.
#include "Content/SkyFawkes/Glow.glsl"

layout(location = 0) centroid in vec3 vPlace;       // in half-widths of the comet
layout(location = 1) flat in vec2 vShape;
layout(location = 0) out vec4 outColor;

void main()
{
    if (gl_FragCoord.z < texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).x)
        discard;
    CraftDraw c = crafts[push.craft];
    if (vShape.x < 0.0)
    {
        // Falls off all the way from the middle, without a flat top, and ends at nothing.
        const float GLARE = 7.0;
        float away = length(vPlace.xy), rest = max(1.0 - away / GLARE, 0.0);
        outColor = vec4(c.hot.rgb * (max(vPlace.z, 0.0) * exp(-1.3 * (sqrt(away * away + 0.09) - 0.3)) * rest * rest), 0.0);
        return;
    }
    float along = clamp(vPlace.x / max(vShape.x, 1.0), -1.0, 1.0);
    float beyond = max(abs(vPlace.x) - vShape.x, 0.0);
    float apart = length(vec2(beyond, vPlace.y));
    float core = exp(-1.6 * apart * apart) * pow(0.5 + 0.5 * along, 1.5);
    float halo = max(1.0 - apart / 5.0, 0.0);
    halo *= halo * 0.05;
    vec3 color = Cooled(mix(c.hot.rgb, c.cool.rgb, smoothstep(0.1, 0.6, vShape.y)), vShape.y);
    outColor = vec4(color * ((core + halo) * max(vPlace.z, 0.0)), 0.0);
}
