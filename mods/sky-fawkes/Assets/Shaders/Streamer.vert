#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - streamers: ribbons of hot gas that leave the craft where the air does and run far back along the trail.
// One instance a path (GasStreams.comp), 24 quads each, facing the camera. Stateless: a streamer is a function of its
// path, the animation phase and a few random numbers.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/GlowBox.glsl"

layout(location = 0) out vec4 vRibbon;      // across -1..1, along 0..1, brightness, own random number
layout(location = 1) out vec4 vPlace;       // distance along the ribbon in body radii, second random number, its length and its half-width in body radii

const int SEGMENTS = 24;
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

// The place at a distance along a path, and the way it goes there: a smooth curve through the path's places, and past
// the last of them on, straightening.
vec3 OnPath(uint first, float run, out vec3 along)
{
    float spacing = StreamSpacing(int(crafts[push.craft].size.y)), at = run / spacing;
    uint last = STREAM_POINTS - 1u;
    if (at >= float(last))
    {
        vec3 end = streams[first + last].xyz, heading = normalize(end - streams[first + last - 1u].xyz);
        float beyond = run - float(last) * spacing, easing = 0.25 * float(last) * spacing;
        along = normalize(vec3(heading.xy * exp(-beyond / easing), heading.z));
        return end + vec3(heading.xy * easing * (1.0 - exp(-beyond / easing)), beyond);
    }
    uint i = uint(at);
    float f = at - float(i);
    vec3 b = streams[first + i].xyz, d = streams[first + i + 1u].xyz;
    vec3 a = i == 0u ? 2.0 * b - d : streams[first + i - 1u].xyz;
    vec3 e = i + 2u > last ? 2.0 * d - b : streams[first + i + 2u].xyz;
    vec3 p1 = 0.5 * (d - a), p2 = a - 2.5 * b + 2.0 * d - 0.5 * e, p3 = 0.5 * (e - a) + 1.5 * (b - d);
    along = normalize(p1 + f * (2.0 * p2 + 3.0 * f * p3) + vec3(0.0, 0.0, 1.0e-4));
    return b + f * (p1 + f * (p2 + f * p3));
}

void main()
{
    CraftDraw c = crafts[push.craft];
    vRibbon = vec4(0.0);
    vPlace = vec4(0.0);
    gl_Position = NOWHERE;

    uint first = uint(gl_InstanceIndex) * STREAM_POINTS;
    vec4 root = streams[first];
    uint seed = uint(gl_InstanceIndex) * 7919u + uint(c.streak.y * 255.0);
    float chance = Random(seed), longness = Random(seed + 1u), fatness = Random(seed + 2u), own = Random(seed + 3u), other = Random(seed + 4u);
    if (root.w < 0.03)
        return;

    float radius = c.size.z, phase = c.camera.w;
    vec2 place = (root.xy - 0.5 * c.size.x) / radius;

    const ivec2 corners[6] = ivec2[6](ivec2(0, 0), ivec2(1, 0), ivec2(0, 1), ivec2(0, 1), ivec2(1, 0), ivec2(1, 1));
    ivec2 corner = corners[gl_VertexIndex % 6];
    float t = float(gl_VertexIndex / 6 + corner.y) / float(SEGMENTS);
    float u = t * t;

    // Most are short and a few run the whole length; neighbours lick out and fall back together.
    float tongue = textureLod(noiseBlock, vec3(place * 0.3, own * 0.13 + phase * (1.0 / 512.0)), 0.0).r;
    float reach = c.streamer.x * mix(0.1, 1.0, pow(longness, 2.2)) * mix(0.6, 1.15, tongue);
    float run = reach * u;

    // The gas's own way round the craft, and a wave that travels down the ribbon.
    float behind = run / radius;
    // A trail drawn longer for being far away has longer, flatter waves: FarLook.Stretch.
    float stretch = pow(max(c.hot.w, 1.0), 0.8);
    vec3 drift = vec3(place * 0.22 + own * 0.05, (behind / stretch - phase) * (3.0 / 256.0));
    vec2 wander = (textureLod(noiseBlock, drift, 0.0).ra - 0.5) * (0.12 + 0.10 * behind / sqrt(stretch)) * radius * smoothstep(0.0, 0.3, t);
    vec3 along, world = OnPath(first, run, along);
    // Behind the craft they draw in to the neck of its wake, which the box is too short and too coarse to show. A craft
    // far wider than its body is spread out, and its parts keep their own.
    vec2 axis = vec2(0.5 * c.size.x);
    float neck = 0.45 * smoothstep(-0.5, 9.0, (world.z - c.size.w) / radius) * (1.0 - smoothstep(1.6, 3.2, length(place)));
    world.xy = mix(world.xy, axis, neck) + wander;

    vec3 toCamera = c.camera.xyz - world;
    float distance_ = max(length(toCamera), 1.0e-3);
    vec3 side = cross(along, toCamera);
    float sine = length(side) / distance_;
    side = sine > 1.0e-4 ? side / (sine * distance_) : vec3(1.0, 0.0, 0.0);
    // Wide where it leaves the hull and narrower all the way back. It opens over the first of it, while it fades in:
    // round the tight bend at the edge a wide ribbon would fold over itself.
    float halfWidth = c.streamer.y * pow(1.0 - 0.9 * u, c.ribbon.x) * mix(0.7, 1.3, fatness) * mix(0.25, 1.0, smoothstep(0.0, 0.9, behind));
    vec4 clip = c.cellToClip * vec4(world, 1.0);
    // Never thinner than a pixel and a half, and wider still far away: thinner ones get dimmer instead, though less
    // than by their width, or the trail of a craft far away would be lost.
    float leastWidth = (0.75 + 0.25 * log2(max(c.hot.w, 1.0))) * max(clip.w, 0.0) / max(c.trail.y, 1.0e-6);
    float dim = sqrt(min(halfWidth / max(leastWidth, 1.0e-6), 1.0));
    float across = float(corner.x) * 2.0 - 1.0;
    world += side * across * max(halfWidth, leastWidth);

    // Gone where the camera is right beside one, or looks along one: a flat ribbon seen on its end is a jagged shard.
    // Sooner in the bend at the edge, where it turns toward the camera and away again.
    float straight = smoothstep(0.3, 1.5, behind);
    float near = c.hull.w > 0.5 ? 1.0 : smoothstep(0.12 * radius, 1.1 * radius, distance_) * smoothstep(1.5, 6.0, distance_ / halfWidth)
        * smoothstep(mix(0.25, 0.04, straight), mix(0.6, 0.2, straight), sine);
    float brightness = root.w * c.streamer.z * mix(0.06, 1.8, chance * chance * chance) / max(sine, 0.5) * near * dim;
    gl_Position = c.cellToClip * vec4(world, 1.0);
    vRibbon = vec4(across, t, brightness, own);
    vPlace = vec4(behind, other, reach / radius, max(halfWidth, leastWidth) / radius);
}
