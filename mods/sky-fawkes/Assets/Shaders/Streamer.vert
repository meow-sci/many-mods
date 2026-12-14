#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - streamers: strands of hot gas that leave the craft where the air does and run far back along the trail.
// One instance a path (GasStreams.comp), in 24 straight pieces. Each piece is a soft round volume, not a flat ribbon: its
// quad only covers what can be seen of it, and Streamer.frag works out the gas along each ray. So it looks right from
// every side, also along the flow. Stateless: a streamer is a function of its path, the animation phase and a few random
// numbers.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/GlowBox.glsl"
#include "Content/SkyFawkes/Tube.glsl"

// Sync with Streamer.frag.
layout(location = 0) out vec3 vCell;             // a place on the ray through this pixel
layout(location = 1) flat out vec4 vFrom;        // one end of the piece from the camera, distance along the streamer in body radii
layout(location = 2) flat out vec4 vTo;          // the other
layout(location = 3) flat out vec4 vWidth;       // half-width of the strand and of the plume round it, at each end
layout(location = 4) flat out vec4 vBright;      // brightness of the two, at each end
layout(location = 5) flat out vec4 vStreamer;    // own random number, second one, length in body radii, nearest to the camera that anything is drawn

layout(location = 6) flat out vec2 vRoot;        // place of its root round the craft's axis in body radii
layout(location = 7) flat out vec4 vNear;        // how close the strand passes by the camera, at each end, 1 not at all; and how far it is spread out for it

// The layer, whatever the target.
#define LAYER (push.layer & 3u)

const int SEGMENTS = 24;
const int PLUME_SEGMENTS = 12;    // the plume alone is too wide and soft to show the finer turns
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);
const float ROOT_PLUME = 0.8;     // share of the plume's glow that is there at the craft's edge already
const float ROOT_WIDE = 2.6;      // how many times wider than itself a strand begins
const float NEAR_WIDE = 0.022;    // half-width of a strand over the view's height from which it spreads out for being close
const float NEAR_FAR = 5.0;       // and the distance from the camera in body radii within which it does. Sync with CloseRadii in PlasmaRenderer.Draw.cs
const float NEAR_SPREAD = 0.6;    // how it spreads with how far it is past both (a power), fainter by as much: the same light
const float NEAR_ROOM = 4.0;      // and never to a half-width over the distance to the camera over this
const vec2 NEAR_HANDED = vec2(1.0, 1.28);  // how far past both (to that power) it goes over to the half-resolution layer of such strands. Sync with Streamer.frag
const float TUCKED = 0.8;         // how much of the way the bow shock pushes them out past a long craft's outline is taken back
const float DRAWN_IN = 0.3;       // and how far behind it they then draw in toward its middle
const vec2 STRAYED = vec2(0.5, 1.2);      // thicknesses of the craft from the hull at which one is left out
const vec2 HANDED = vec2(0.35, 0.85);     // how far formed a strand goes over from the plume's layer to its own. Sync with Streamer.frag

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
    vec2 hull;          // where it last was by the hull, across the flow from its root, in cells
    float own, other, cluster, reach;
};

// Where a streamer is at a distance along it, in cells.
vec3 Along(Strand s, float run)
{
    CraftDraw c = crafts[push.craft];
    float radius = c.size.z, phase = c.camera.w, behind = run / radius, wild = c.ribbon.y, craft = c.streak.y * 7.3;
    // A trail drawn longer for being far away has longer, flatter waves: FarLook.Stretch.
    float stretch = pow(max(c.hot.w / 1.5, 1.0), 0.8), lag = behind / stretch, sway = behind / sqrt(stretch);

    // The gas's own way round the craft, and a wave that travels down the ribbon.
    vec3 world = OnPath(s.first, run);
    vec3 drift = vec3(s.place * 0.22 + s.own * 0.05, (lag - phase) * (3.0 / 256.0));
    vec2 wander = (textureLod(noiseBlock, drift, 0.0).ra - 0.5) * (0.12 + 0.10 * sway) * c.ribbon.z * radius * smoothstep(0.0, 0.3, sqrt(run / s.reach));
    // The shock of a craft much longer than it is thick stands far off, and the gas's way round it ran well outside the
    // craft. There the streamers keep nearer to where they left it, and draw in over the first lengths behind it.
    float longer = Longer(c);
    world.xy = mix(world.xy, vec2(0.5 * c.size.x) + s.place * radius + s.hull, TUCKED * longer);
    // Behind the craft they draw in to the neck of its wake, which the box is too short and too coarse to show. A craft
    // far wider than its body is spread out, and its parts keep their own.
    vec2 axis = vec2(0.5 * c.size.x);
    float neck = 0.45 * smoothstep(-0.5, 9.0, (world.z - c.size.w) / radius) * (1.0 - smoothstep(1.6, 3.2, length(s.place)));
    neck = max(neck, DRAWN_IN * longer * smoothstep(0.0, 3.5, behind * c.ribbon.z));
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

// One end of a piece.
struct End
{
    vec3 at;            // from the camera, in cells
    float behind;       // in body radii
    vec2 width, bright; // of the strand and of the plume
};

void main()
{
    CraftDraw c = crafts[push.craft];
    vCell = vec3(0.0);
    vFrom = vTo = vWidth = vBright = vStreamer = vec4(0.0);
    vRoot = vec2(0.0);
    gl_Position = NOWHERE;

    uint first = uint(gl_InstanceIndex) * STREAM_POINTS;
    vec4 root = streams[first];
    uint seed = uint(gl_InstanceIndex) * 7919u + uint(c.streak.y * 255.0);
    float chance = Random(seed), longness = Random(seed + 1u), fatness = Random(seed + 2u), own = Random(seed + 3u), other = Random(seed + 4u);
    if (root.w < 0.03)
        return;

    float radius = c.size.z, phase = c.camera.w;
    vec2 place = (root.xy - 0.5 * c.size.x) / radius;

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

    // A few are far hotter than the rest, but none so much that it burns out to a flat bar.
    float heat = mix(0.06, 1.8, pow(chance, 3.0 + wild) * (1.0 + 0.25 * wild)) * lively;
    heat = mix(heat, 1.15 * heat / (1.0 + 0.3 * heat), min(wild, 1.0));
    // One that went on along the shock of a long craft, far from any hull, would begin in the clean air beside the rest.
    vec3 hull = vec3(streams[first + 1u].w, streams[first + 2u].w, streams[first + 3u].w);
    float astray = Longer(c) * smoothstep(STRAYED.x, STRAYED.y, length(hull) / (radius * c.ribbon.z));
    float level = root.w * c.streamer.z * (1.0 - astray);
    Strand strand = Strand(first, place, hull.xy, own, other, cluster, reach);
    End ends[2];
    float handed[2], spreadOut[2], spread[2];
    for (int i = 0; i < 2; ++i)
    {
        float t = float(gl_VertexIndex / 6 + i) / float(LAYER == 1u ? PLUME_SEGMENTS : SEGMENTS), u = t * t, run = reach * u, behind = run / radius;
        vec3 world = Along(strand, run);
        // Wide where it leaves the hull and narrower all the way back.
        float halfWidth = c.streamer.y * pow(1.0 - 0.9 * u, c.ribbon.x) * mix(0.7, 1.3, fatness) * exp(wild * (0.9 * fatness - 0.6));
        // All this goes by the craft's thickness: the body radius of one side-on is many times that.
        float risen = behind / c.ribbon.z;
        // The plume round it opens over the first of it, while it fades in.
        float narrow = halfWidth * mix(0.2, 1.0, smoothstep(0.0, max(0.9, 5.0 * halfWidth / (radius * c.ribbon.z)), risen));
        // A strand has no place where it begins. Its light is there from the craft's edge on, spread out as wide as the
        // gap to the next one and as faint as that makes it, and draws together into the strand over its own distance:
        // nowhere does a narrow bright thing come up out of the glow. A short one never gets there and stays a swell in
        // the plume.
        // So wide and soft it is drawn with the plume, at half the view's resolution, and goes over to the strand's own
        // layer as it narrows (Streamer.frag): the same light, at a quarter of the pixels where there are most of them.
        float forming = Forming(c, other, reach / radius);
        float formed = smoothstep(0.0, 1.0, behind / forming), loose = mix(ROOT_WIDE, 1.0, formed);
        halfWidth *= loose;
        // Never thinner than a pixel and a half, and wider still far away: a thinner one is dimmer by as much instead, so
        // it gives the light it would give if the picture of a near one were made smaller.
        float w = (c.cellToClip * vec4(world, 1.0)).w;
        float leastWidth = (0.75 + 0.25 * log2(max(c.hot.w, 1.0))) * max(w, 0.0) / max(c.trail.y, 1.0e-6);
        float dim = min(halfWidth / max(leastWidth, 1.0e-6), 1.0);
        halfWidth = max(halfWidth, leastWidth);
        // Nor is it a beam when it passes close by the camera, as it does seen from inside the trail: a strand is a
        // fine bright thread from where a craft is looked at, and one a few metres off that fills a twentieth of the
        // view would be a bar of light with sides. Nearer than NEAR_FAR body radii and wider than NEAR_WIDE of the
        // view's height (by the width it has once formed) it spreads out, the nearer the more, and is fainter by as
        // much: the same light over more of the view. Only where the renderer draws the layer of such strands
        // (copies.z): not from the cabin, where the gas streams past the windows.
        float away = max(length(world - c.camera.xyz), 1.0e-4);
        float close = min(halfWidth / loose * c.trail.y * push.pixel.y / (max(w, 1.0e-4) * NEAR_WIDE), NEAR_FAR * radius / away);
        close = c.copies.z > 0.5 ? max(close, 1.0) : 1.0;
        // So close it is drawn at half resolution, in a layer of its own after the plume's: at full resolution the
        // strands by the camera were most of what a view from inside the trail cost.
        spreadOut[i] = close = pow(close, NEAR_SPREAD);
        // Never so wide that the camera is in it: nothing of a strand is drawn that near (Streamer.frag), and its light
        // would be gone from the view.
        spread[i] = close = min(close, max(away / (NEAR_ROOM * halfWidth), 1.0));
        dim /= close;
        halfWidth *= close;
        // Round each a soft glow spreads out on the way back and runs into the next one's. Together they are the plume,
        // which has the outline of the whole bundle, and the streamers are the brighter strands in it. It goes on
        // widening until it reaches across the bundle: the streamers stay a body radius apart all the way back, which is
        // what is seen of a craft some way off.
        // It is there from the craft's edge on, as wide as the gap to the next one: the glow of the hot layer runs on
        // in it without a break, and the strands come up inside it further back.
        float spread = max(narrow, radius * c.ribbon.z * min(0.2 + 0.1 * risen, min(0.4 + 0.05 * risen, 1.1)) * (1.0 - 0.3 * u));
        float merged = smoothstep(0.2, 3.5, risen);
        // Further back the strands give way to it.
        float back = smoothstep(4.0, 14.0, risen);
        // In the plume none stands out: the hot and the faint ones have mixed.
        float plume = c.ribbon.w * mix(heat, 0.6 * lively, 0.8) * 0.7 * (1.0 + 1.3 * back) * c.streamer.y / max(spread, c.streamer.y);
        ends[i] = End(world - c.camera.xyz, behind, vec2(halfWidth, spread),
            level * vec2(dim * heat / loose * mix(1.0, 0.85, merged) * mix(1.0, 0.45, back), plume * mix(ROOT_PLUME, 1.0, merged)));
        if (LAYER >= 2u)
            ends[i] = End(ends[i].at, behind, vec2(halfWidth), vec2(ends[i].bright.x, 0.0));
        handed[i] = formed;
    }

    // The strand's own layer has nothing of it before it has formed that far, and the plume's nothing after.
    if (LAYER >= 2u && handed[1] <= HANDED.x)
        return;
    if (LAYER == 2u ? min(spreadOut[0], spreadOut[1]) >= NEAR_HANDED.y : LAYER == 3u && max(spreadOut[0], spreadOut[1]) <= NEAR_HANDED.x)
        return;
    End a = ends[0], b = ends[1];
    if (LAYER == 1u && handed[0] >= HANDED.y)
    {
        a = End(a.at, a.behind, a.width.yy, vec2(0.0, a.bright.y));
        b = End(b.at, b.behind, b.width.yy, vec2(0.0, b.bright.y));
    }
    vec3 from = a.at, to = b.at;
    vec2 part;
    float wide = max(max(a.width.x, a.width.y), max(b.width.x, b.width.y));
    if (!Clear(c.cellToClip, wide, from, to, part))
        return;
    const vec2 corners[6] = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(-1, 1), vec2(-1, 1), vec2(1, -1), vec2(1, 1));
    vCell = Corner(from, to, wide, corners[gl_VertexIndex % 6]);
    gl_Position = c.cellToClip * vec4(c.camera.xyz + vCell, 1.0);

    vFrom = vec4(from, mix(a.behind, b.behind, part.x));
    vTo = vec4(to, mix(a.behind, b.behind, part.y));
    vWidth = vec4(mix(a.width, b.width, part.x), mix(a.width, b.width, part.y));
    vBright = vec4(mix(a.bright, b.bright, part.x), mix(a.bright, b.bright, part.y));
    vStreamer = vec4(own, other, reach / radius, CLOSEST * wide);
    vRoot = place;
    vNear = vec4(mix(spreadOut[0], spreadOut[1], part.x), mix(spreadOut[0], spreadOut[1], part.y), mix(spread[0], spread[1], part.x), mix(spread[0], spread[1], part.y));
}
