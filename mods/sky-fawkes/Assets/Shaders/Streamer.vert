#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - streamers: ribbons of hot gas that tear off the hull and run far back along the trail. One instance a
// surface point (GasEmitters.comp), 12 quads each, facing the camera. Stateless: a streamer is a function of its
// point, the animation phase and a few random numbers.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/GlowBox.glsl"

layout(location = 0) out vec4 vRibbon;      // across -1..1, along 0..1, brightness, own random number
layout(location = 1) out vec4 vPlace;       // distance along the flow in body radii, second random number, view distance, how hot the root is

const int SEGMENTS = 12;
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

void main()
{
    CraftDraw c = crafts[push.craft];
    vRibbon = vec4(0.0);
    vPlace = vec4(0.0);
    gl_Position = NOWHERE;

    vec4 point = emitters[2 * gl_InstanceIndex], surface = emitters[2 * gl_InstanceIndex + 1];
    uint seed = uint(gl_InstanceIndex) * 7919u + uint(c.streak.y * 255.0);
    float chance = Random(seed), longness = Random(seed + 1u), fatness = Random(seed + 2u), own = Random(seed + 3u), other = Random(seed + 4u);
    if (point.w < 0.5)
        return;

    vec3 box = vec3(c.size.xx, c.size.y);
    vec4 p = vec4(point.xyz, 1.0);
    vec3 root = vec3(dot(c.cellFromAsmbX, p), dot(c.cellFromAsmbY, p), dot(c.cellFromAsmbZ, p));
    vec3 normal = normalize(vec3(dot(c.cellFromAsmbX.xyz, surface.xyz), dot(c.cellFromAsmbY.xyz, surface.xyz), dot(c.cellFromAsmbZ.xyz, surface.xyz)));
    root += normal * 0.6;

    // Gas tears off where the hull turns away from the flow, with nothing standing behind.
    float leaving = smoothstep(-0.25, 0.15, normal.z);
    for (int i = 1; i <= 4; ++i)
        leaving *= smoothstep(0.3, 0.9, textureLod(field, (root + vec3(0.0, 0.0, float(i * i) * 1.6)) / box, 0.0).w);
    vec4 gas = textureLod(field, (root + vec3(normal.xy * 1.5, 4.0)) / box, 0.0);
    float lit = smoothstep(0.02, 0.35, gas.x + gas.y);
    float shed = leaving * lit;
    if (shed < 0.03)
        return;

    float radius = c.size.z, phase = c.camera.w;
    vec2 place = (root.xy - 0.5 * c.size.x) / radius;

    const ivec2 corners[6] = ivec2[6](ivec2(0, 0), ivec2(1, 0), ivec2(0, 1), ivec2(0, 1), ivec2(1, 0), ivec2(1, 1));
    ivec2 corner = corners[gl_VertexIndex % 6];
    float t = float(gl_VertexIndex / 6 + corner.y) / float(SEGMENTS);
    float u = pow(t, 1.7);

    // Most are short and a few run the whole length; neighbours lick out and fall back together.
    float tongue = textureLod(noiseBlock, vec3(place * 0.3, own * 0.13 + phase * (1.0 / 512.0)), 0.0).r;
    float reach = c.streamer.x * mix(0.1, 1.0, pow(longness, 2.2)) * mix(0.6, 1.15, tongue);
    float run = reach * u;

    // Behind the craft the flow closes in on the axis, then runs straight; a wave travels down the ribbon.
    float behind = run / radius;
    float close_ = 1.0 - 0.42 * smoothstep(0.0, 7.0, behind) * (1.0 - smoothstep(1.6, 3.2, length(place)));
    // A trail drawn longer for being far away has longer, flatter waves: FarLook.Stretch.
    float stretch = pow(max(c.hot.w, 1.0), 0.8);
    vec3 drift = vec3(place * 0.22 + own * 0.05, (behind / stretch - phase) * (3.0 / 256.0));
    vec2 wander = (textureLod(noiseBlock, drift, 0.0).ra - 0.5) * (0.12 + 0.10 * behind / sqrt(stretch)) * radius * smoothstep(0.0, 0.3, t);
    vec3 axis = vec3(0.5 * c.size.xx, 0.0);
    vec3 world = vec3(axis.xy + (root.xy - axis.xy) * close_ + wander, root.z + run);

    vec3 toCamera = c.camera.xyz - world;
    float distance_ = max(length(toCamera), 1.0e-3);
    vec3 side = cross(vec3(0.0, 0.0, 1.0), toCamera);
    float sine = length(side) / distance_;
    side = sine > 1.0e-4 ? side / (sine * distance_) : vec3(1.0, 0.0, 0.0);
    float halfWidth = c.streamer.y * mix(0.6, 2.4, pow(u, 0.6)) * mix(0.6, 1.5, fatness * fatness);
    vec4 clip = c.cellToClip * vec4(world, 1.0);
    // Never thinner than a pixel and a half, and wider still far away: thinner ones get dimmer instead, though less
    // than by their width, or the trail of a craft far away would be lost.
    float leastWidth = (0.75 + 0.25 * log2(max(c.hot.w, 1.0))) * max(clip.w, 0.0) / max(c.trail.y, 1.0e-6);
    float dim = sqrt(min(halfWidth / max(leastWidth, 1.0e-6), 1.0));
    float across = float(corner.x) * 2.0 - 1.0;
    world += side * across * max(halfWidth, leastWidth);

    float near = c.hull.w > 0.5 ? 1.0 : smoothstep(0.12 * radius, 1.1 * radius, distance_);
    float brightness = shed * c.streamer.z * mix(0.06, 1.8, chance * chance * chance) / max(sine, 0.5) * near * dim;
    gl_Position = c.cellToClip * vec4(world, 1.0);
    vRibbon = vec4(across, t, brightness, own);
    vPlace = vec4((world.z - root.z) / radius, other, reach / radius, gas.x);
}
