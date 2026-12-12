#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - streamers: ribbons of hot gas that leave the craft where the air does and run far back along the trail.
// One instance a path (GasStreams.comp), 24 quads each, facing the camera. Stateless: a streamer is a function of its
// path, the animation phase and a few random numbers.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/GlowBox.glsl"

layout(location = 0) out vec4 vRibbon;      // across in body radii, along 0..1, brightness, own random number
layout(location = 1) out vec4 vPlace;       // distance along the ribbon in body radii, second random number, its length and its half-width in body radii

layout(location = 2) out vec4 vWisp;       // place in the plume's pattern in body radii, the strand's own half-width in body radii, brightness of the plume round it

const int SEGMENTS = 24;
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

// The place at a distance along a path: a smooth curve through the path's places, and past the last of them on,
// straightening.
vec3 OnPath(uint first, float run)
{
    float spacing = StreamSpacing(int(crafts[push.craft].size.y)), at = run / spacing;
    uint last = STREAM_POINTS - 1u;
    if (at >= float(last))
    {
        vec3 end = streams[first + last].xyz, heading = normalize(end - streams[first + last - 1u].xyz);
        float beyond = run - float(last) * spacing, easing = 0.25 * float(last) * spacing;
        return end + vec3(heading.xy * easing * (1.0 - exp(-beyond / easing)), beyond);
    }
    uint i = uint(at);
    float f = at - float(i);
    vec3 b = streams[first + i].xyz, d = streams[first + i + 1u].xyz;
    vec3 a = i == 0u ? 2.0 * b - d : streams[first + i - 1u].xyz;
    vec3 e = i + 2u > last ? 2.0 * d - b : streams[first + i + 2u].xyz;
    vec3 p1 = 0.5 * (d - a), p2 = a - 2.5 * b + 2.0 * d - 0.5 * e, p3 = 0.5 * (e - a) + 1.5 * (b - d);
    return b + f * (p1 + f * (p2 + f * p3));
}

// Noise with 8 features a unit, about -1..1.
vec2 Swing(vec3 at) { return clamp((textureLod(noiseBlock, at, 0.0).ra - 0.5) * 2.4, -1.0, 1.0); }

// What sets one streamer apart, for Along.
struct Strand
{
    uint first;
    vec2 place;         // of its root round the craft's axis, in body radii
    float own, other, cluster, reach;
};

// Where a streamer is at a distance along it, in cells.
vec3 Along(Strand s, float run)
{
    CraftDraw c = crafts[push.craft];
    float radius = c.size.z, phase = c.camera.w, behind = run / radius, wild = c.ribbon.y, craft = c.streak.y * 7.3;
    // A trail drawn longer for being far away has longer, flatter waves: FarLook.Stretch.
    float stretch = pow(max(c.hot.w, 1.0), 0.8), lag = behind / stretch, sway = behind / sqrt(stretch);

    // The gas's own way round the craft, and a wave that travels down the ribbon.
    vec3 world = OnPath(s.first, run);
    vec3 drift = vec3(s.place * 0.22 + s.own * 0.05, (lag - phase) * (3.0 / 256.0));
    vec2 wander = (textureLod(noiseBlock, drift, 0.0).ra - 0.5) * (0.12 + 0.10 * sway) * c.ribbon.z * radius * smoothstep(0.0, 0.3, sqrt(run / s.reach));
    // Behind the craft they draw in to the neck of its wake, which the box is too short and too coarse to show. A craft
    // far wider than its body is spread out, and its parts keep their own.
    vec2 axis = vec2(0.5 * c.size.x);
    float neck = 0.45 * smoothstep(-0.5, 9.0, (world.z - c.size.w) / radius) * (1.0 - smoothstep(1.6, 3.2, length(s.place)));
    neck = min(neck * exp(wild * (0.5 * s.other - 0.2)), 0.85);
    // Some stand off from the rest. All of them sway together, the more the further back, and slow eddies on the way
    // push neighbours together and apart again.
    // No further than it is thick, or along a craft side-on they would cross one another.
    float loose = smoothstep(0.5, 5.0, behind), thick = c.ribbon.z * radius;
    vec2 off = world.xy - axis;
    off *= min(1.0, 1.5 * thick / max(length(off), 1.0e-3));
    world.xy += off * (wild * loose * (0.2 * s.cluster + 0.15 * (fract(s.own * 7.0) - 0.5)));
    vec2 eddy = Swing(vec3(s.place * 0.12 + craft, lag * (1.0 / 96.0) - phase * (1.0 / 512.0)));
    vec2 bend = Swing(vec3(craft, 0.3, lag * (1.0 / 256.0) - phase * (1.0 / 1024.0)));
    vec2 astray = (eddy * 0.06 + bend * 0.05) * sway;
    astray *= wild * thick * loose / (1.0 + 0.35 * length(astray));
    world.xy = mix(world.xy, axis, neck) + wander + astray;
    return world;
}

void main()
{
    CraftDraw c = crafts[push.craft];
    vRibbon = vec4(0.0);
    vPlace = vec4(0.0);
    vWisp = vec4(0.0);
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

    // Variation. The flow off a craft is never the same all round: one side leads for some seconds, streamers stand in
    // clusters with gaps between, and each comes and goes. Neighbours read the same slow noise, so they do it together.
    // The phase repeats after 32768, hence the powers of two.
    float wild = c.ribbon.y, craft = c.streak.y * 7.3;
    // What a side or a cluster gains the one across the craft loses, so the trail as a whole never goes dark.
    float slow = phase * (1.0 / 8192.0), quick = phase * (1.0 / 4096.0);
    float leading = 0.7 * (Swing(vec3(craft + place * 0.06, slow)).x - Swing(vec3(craft - place * 0.06, slow)).x);
    float cluster = 0.7 * (Swing(vec3(craft + 0.4 + place * 0.17, quick)).x - Swing(vec3(craft + 0.4 - place * 0.17, quick)).x);
    float breath = Swing(vec3(own, other, phase * (1.0 / 2048.0))).x;
    float lively = exp(wild * (0.8 * leading + 0.5 * cluster) - 0.07 * wild * wild) * mix(1.0, 0.5 + smoothstep(-0.6, 0.6, breath), min(wild, 1.0));

    // Some are short and some run the whole length; neighbours lick out and fall back together.
    float tongue = textureLod(noiseBlock, vec3(place * 0.3, own * 0.13 + phase * (1.0 / 512.0)), 0.0).r;
    float reach = c.streamer.x * mix(0.1, 1.0, pow(longness, 1.4)) * mix(0.6, 1.15, tongue);
    reach = min(reach * exp(wild * (0.4 * cluster + 0.4 * breath + 0.25 * leading)), c.streamer.x * 1.15);
    float run = reach * u;

    Strand strand = Strand(first, place, own, other, cluster, reach);
    float behind = run / radius, ahead = max(0.01 * reach, 0.15 * radius);
    vec3 world = Along(strand, run);
    // The way it really goes, sway and all: it is turned to face the camera about that.
    vec3 along = normalize(Along(strand, run + ahead) - Along(strand, max(run - ahead, 0.0)) + vec3(0.0, 0.0, 1.0e-4));

    vec3 toCamera = c.camera.xyz - world;
    float distance_ = max(length(toCamera), 1.0e-3);
    vec3 side = cross(along, toCamera);
    float sine = length(side) / distance_;
    side = sine > 1.0e-4 ? side / (sine * distance_) : vec3(1.0, 0.0, 0.0);
    // Wide where it leaves the hull and narrower all the way back. It opens over the first of it, while it fades in:
    // round the tight bend at the edge a wide ribbon would fold over itself.
    float halfWidth = c.streamer.y * pow(1.0 - 0.9 * u, c.ribbon.x) * mix(0.7, 1.3, fatness) * exp(wild * (0.9 * fatness - 0.6));
    // All this goes by the craft's thickness: the body radius of one side-on is many times that.
    float risen = behind / c.ribbon.z;
    halfWidth *= mix(0.2, 1.0, smoothstep(0.0, max(0.9, 5.0 * halfWidth / (radius * c.ribbon.z)), risen));
    vec4 clip = c.cellToClip * vec4(world, 1.0);
    // Never thinner than a pixel and a half, and wider still far away: thinner ones get dimmer instead, though less
    // than by their width, or the trail of a craft far away would be lost.
    float leastWidth = (0.75 + 0.25 * log2(max(c.hot.w, 1.0))) * max(clip.w, 0.0) / max(c.trail.y, 1.0e-6);
    float dim = sqrt(min(halfWidth / max(leastWidth, 1.0e-6), 1.0));
    float across = float(corner.x) * 2.0 - 1.0;
    halfWidth = max(halfWidth, leastWidth);
    // Round each a soft glow spreads out on the way back and runs into the next one's. Together they are the plume, which
    // has the outline of the whole bundle, and the streamers are the brighter strands in it. It goes on widening until it
    // reaches across the bundle: the streamers stay a body radius apart all the way back, which is what is seen of a
    // craft some way off.
    float spread = max(halfWidth, radius * c.ribbon.z * min(0.2 * smoothstep(0.0, 1.2, risen) + 0.1 * risen, min(0.4 + 0.05 * risen, 1.1)) * (1.0 - 0.3 * u)), merged = smoothstep(0.2, 3.5, risen);
    world += side * across * spread;

    // Gone where the camera is right beside one, or looks along one: a flat ribbon seen on its end is a jagged shard.
    // Sooner in the bend at the edge, where it turns toward the camera and away again.
    float straight = smoothstep(0.3, 1.5, risen);
    float near = c.hull.w > 0.5 ? 1.0 : smoothstep(0.12 * radius, 1.1 * radius, distance_) * smoothstep(1.0, 4.0, distance_ / spread)
        * smoothstep(mix(0.25, 0.04, straight), mix(0.6, 0.2, straight), sine);
    // A few are far hotter than the rest, but none so much that it burns out to a flat bar.
    float heat = mix(0.06, 1.8, pow(chance, 3.0 + wild) * (1.0 + 0.25 * wild)) * lively;
    heat = mix(heat, 1.15 * heat / (1.0 + 0.3 * heat), min(wild, 1.0));
    float level = root.w * c.streamer.z / max(sine, 0.5) * near * dim;
    // Further back, and where they are finer than a pixel, the strands give way to it.
    float back = smoothstep(4.0, 14.0, risen), fine = 1.0 - dim;
    // In the plume none stands out: the hot and the faint ones have mixed.
    float plume = c.ribbon.w * mix(heat, 0.6 * lively, 0.8) * 0.7 * (1.0 + 1.3 * back + fine) * c.streamer.y / max(spread, c.streamer.y);
    gl_Position = c.cellToClip * vec4(world, 1.0);
    // The place across is a length: as a share of a width that changes it would bend where the two triangles meet.
    vRibbon = vec4(across * spread / radius, t, level * heat * mix(1.0, 0.85, merged) * mix(1.0, 0.45, max(back, fine)), own);
    vPlace = vec4(behind, other, reach / radius, spread / radius);
    // By its root, and not by where it has got to, so that the wisps run along the flow wherever that turns.
    vWisp = vec4(place + side.xy * across * spread / radius, halfWidth / radius, level * plume * merged);
}
