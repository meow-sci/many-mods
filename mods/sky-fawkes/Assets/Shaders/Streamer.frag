#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - streamers: additive radiance, white-hot at the root, cooling through the trail's colour. Each is a
// strand broken into filaments, in a soft plume that runs into its neighbours' and shares one pattern of wisps with
// them. The scene's depth is tested here, as it is not attached.
#include "Content/SkyFawkes/Glow.glsl"

layout(location = 0) centroid in vec4 vRibbon;
layout(location = 1) centroid in vec4 vPlace;
layout(location = 2) centroid in vec4 vWisp;
layout(location = 0) out vec4 outColor;

void main()
{
    if (gl_FragCoord.z < texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).x)
        discard;
    CraftDraw c = crafts[push.craft];
    float across = clamp(vRibbon.x / max(vPlace.w, 1.0e-4), -1.0, 1.0), t = clamp(vRibbon.y, 0.0, 1.0);
    float inside = vRibbon.x / max(vWisp.z, 1.0e-4);
    float soft = max(1.0 - inside * inside, 0.0), wide = 1.0 - across * across;
    soft *= soft;
    wide *= wide * wide;

    float own = vRibbon.w, along = vPlace.x - c.camera.w * mix(0.95, 1.05, own);
    // Each ribbon has its own speed, so its pattern repeats at its own phase: the block is read at whole repeats only.
    // The strands are as fine in a wide ribbon as in a narrow one, and it loses the outer ones as it narrows.
    vec4 n = texture(noiseBlock, vec3(across * vPlace.w * 0.45 + own * 3.0, vPlace.y * 5.0, along * (9.0 / 256.0)));
    float filament = 1.0 - abs(2.0 * n.g - 1.0);
    float pattern = mix(1.0, smoothstep(0.2, 0.75, filament * 0.6 + n.r * 0.5) * 1.9, c.streak.x * smoothstep(0.0, 0.12, t));
    // It frays toward its end.
    pattern *= smoothstep(0.75 * t * t, 0.75 * t * t + 0.3, n.b * 0.5 + n.r * 0.5);
    // The wisps of the plume: fine ones drawn out along the flow, in denser and thinner banks of gas.
    float carried = vPlace.x - c.camera.w;
    vec4 fine = texture(noiseBlock, vec3(vWisp.xy * (0.3 / c.ribbon.z), carried * (6.0 / 256.0)));
    vec2 bank = texture(noiseBlock, vec3(vWisp.xy * (0.1 / c.ribbon.z) + c.streak.y * 5.1, carried * (3.0 / 256.0))).ra;
    float wisps = mix(1.0, 0.3 + 1.4 * smoothstep(0.25, 0.75, 0.55 * fine.g + 0.45 * fine.r), c.streak.x);
    wisps *= max(1.0 + min(c.ribbon.y, 2.0) * 1.6 * (0.6 * bank.x + 0.4 * bank.y - 0.5), 0.0);
    wisps *= smoothstep(0.75 * t * t, 0.75 * t * t + 0.4, fine.r);
    // Far away the filaments are finer than a pixel and would break the trail up into dashes.
    pattern = mix(0.7, pattern, 1.0 / max(c.hot.w, 1.0));
    wisps = mix(0.8, wisps, 1.0 / max(c.hot.w, 1.0));

    // Each comes out of the glow at the craft's edge over its own distance, from the glow's own colour, so that the
    // roots never line up into an edge.
    float rise = vPlace.x / min(c.ribbon.z * mix(0.5, 2.0, vPlace.y), 0.45 * vPlace.z);
    float fade = smoothstep(0.0, 1.0, rise) * exp(-2.2 * t) * (1.0 - t);
    vec3 color = mix(c.hot.rgb, c.cool.rgb, smoothstep(0.0, 1.0, 0.7 * rise));
    float glow = fade * (soft * pattern * max(vRibbon.z, 0.0) + wide * wisps * max(vWisp.w, 0.0));
    outColor = vec4(Cooled(color, t * 0.9) * glow, 1.0 - exp(-c.streamer.w * glow));
}
