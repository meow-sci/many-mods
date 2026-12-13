#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - sparks: additive radiance of a comet with a bright head and of its halo.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/Tube.glsl"

layout(location = 0) centroid in vec3 vPlace;
layout(location = 1) flat in vec2 vShape;
layout(location = 2) centroid in vec3 vCell;
layout(location = 3) flat in vec3 vFrom;
layout(location = 4) flat in vec3 vTo;
layout(location = 0) out vec4 outColor;

// Spread of the bell curve across it, over its half-width.
const float BELL = 0.56;

void main()
{
    float depth = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).x;
    CraftDraw c = crafts[push.craft];
    if (vShape.x < 0.0)
    {
        if (gl_FragCoord.z < depth)
            discard;
        // Falls off all the way from the middle, without a flat top, and ends at nothing.
        const float GLARE = 7.0;
        float away = length(vPlace.xy), rest = max(1.0 - away / GLARE, 0.0);
        outColor = vec4(c.hot.rgb * (max(vPlace.z, 0.0) * exp(-1.3 * (sqrt(away * away + 0.09) - 0.3)) * rest * rest), 0.0);
        return;
    }
    vec3 ray = normalize(vCell);
    Meeting m;
    if (!Meet(vFrom, vTo, ray, SceneHit(c.cellToClip, c.camera.xyz, ray, depth), 0.05 * vShape.x, m))
        discard;
    float apart = length(m.offset) / vShape.x;
    // Brightest and widest at the head, drawn out to a fine tail. Seen on its end it is a round speck.
    float bell = BELL * vShape.x * mix(0.35, 1.0, m.at * m.at);
    float core = exp(-0.5 * m.beside2 / (bell * bell)) * Share(m, vec2(BELL * vShape.x)).x / max(m.sine, 0.2) * pow(m.at, 1.5);
    float halo = max(1.0 - apart / 5.0, 0.0);
    halo *= halo * 0.05;
    vec3 color = Cooled(mix(c.hot.rgb, c.cool.rgb, smoothstep(0.1, 0.6, vShape.y)), vShape.y);
    outColor = vec4(color * ((core + halo) * max(vPlace.z, 0.0)), 0.0);
}
