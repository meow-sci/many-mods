#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - sparks: burning specks shed from the hottest parts of the hull and swept back with the gas. One quad an
// instance: a comet along its path in front of a faint halo. Stateless, like the streamers. Where the craft is far
// away the first instance is the glare round it instead.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/GlowBox.glsl"
#include "Content/SkyFawkes/Tube.glsl"

layout(location = 0) out vec3 vPlace;       // place in the glare, brightness
layout(location = 1) flat out vec2 vShape;  // half-width (-1 for the glare), how far it has cooled
layout(location = 2) out vec3 vCell;        // a place on the ray through this pixel
layout(location = 3) flat out vec3 vFrom;   // tail of the comet from the camera
layout(location = 4) flat out vec3 vTo;     // its head

// Sync with GLARE in Spark.frag.
const float GLARE = 7.0;
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

// The middle of the hottest gas on the hull, in cells: before the shield of a capsule, along the belly of a launcher.
vec3 Hottest(CraftDraw c)
{
    // Few: each is a read from the whole box, taken one after the other in every vertex of the glare.
    const int SAMPLES = 16;
    vec3 box = vec3(c.size.xx, c.size.y), sum = vec3(0.0);
    float weights = 0.0;
    int count = emitters.length() / 2, each = max(count / SAMPLES, 1);
    for (int i = 0; i < SAMPLES; ++i)
    {
        int index = (i * each) % count;
        vec4 point = emitters[2 * index], surface = emitters[2 * index + 1];
        if (point.w < 0.5)
            continue;
        vec4 p = vec4(point.xyz, 1.0);
        vec3 at = vec3(dot(c.cellFromAsmbX, p), dot(c.cellFromAsmbY, p), dot(c.cellFromAsmbZ, p));
        at += normalize(vec3(dot(c.cellFromAsmbX.xyz, surface.xyz), dot(c.cellFromAsmbY.xyz, surface.xyz), dot(c.cellFromAsmbZ.xyz, surface.xyz)));
        float heat = textureLod(field, at / box, 0.0).z;
        heat *= heat;
        sum += at * heat * heat;
        weights += heat * heat;
    }
    return weights > 1.0e-4 ? sum / weights : vec3(0.5 * c.size.xx, max(c.size.w - 2.0 * c.size.z, 0.0));
}

void main()
{
    CraftDraw c = crafts[push.craft];
    vPlace = vec3(0.0);
    vShape = vec2(1.0, 0.0);
    vCell = vec3(0.0, 0.0, 1.0);
    vFrom = vTo = vec3(0.0);
    gl_Position = NOWHERE;

    const vec2 corners[6] = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(-1, 1), vec2(-1, 1), vec2(1, -1), vec2(1, 1));
    vec2 corner = corners[gl_VertexIndex % 6];
    if (c.cool.w > 0.0 && gl_InstanceIndex == 0)
    {
        vec3 middle = Hottest(c);
        float w = (c.cellToClip * vec4(middle, 1.0)).w;
        float tall = c.size.z * c.trail.y / max(w, 1.0e-6) * push.pixel.y;
        // While the craft can be made out this is a soft shine round its hot side, which its own hull can hide. It
        // gathers into a point of light as the craft shrinks to a few pixels.
        float point = 1.0 - smoothstep(0.0015, 0.007, tall);
        middle += normalize(c.camera.xyz - middle) * c.size.z * mix(1.0, 4.0, point);
        gl_Position = c.cellToClip * vec4(middle, 1.0);
        gl_Position.xy += corner * GLARE * c.cool.w * 2.0 * push.pixel * gl_Position.w;
        // Its brightest is held down: what is far above white shows as a flat disc with an edge, however soft it is.
        float full = max(c.hot.r, max(c.hot.g, c.hot.b)), most = mix(0.8, 8.0, point * point);
        vPlace = vec3(corner * GLARE, most / (most + full) * (1.0 - 1.0 / c.hot.w) * (1.0 - smoothstep(0.005, 0.022, tall)));
        vShape = vec2(-1.0, 0.0);
        return;
    }

    int count = emitters.length() / 2;
    int index = gl_InstanceIndex % count;
    vec4 point = emitters[2 * index], surface = emitters[2 * index + 1];
    if (point.w < 0.5)
        return;

    // The phase runs through lives of the slot; each life has its own random numbers.
    uint slot = uint(gl_InstanceIndex) * 6011u + uint(c.streak.y * 255.0) * 131u;
    float period = mix(90.0, 300.0, Random(slot));
    float clock = c.camera.w / period + Random(slot + 1u);
    uint life = slot + uint(int(floor(clock))) * 977u;
    float lasting = mix(0.35, 0.7, Random(life + 2u));
    float age = fract(clock) / lasting;
    if (age >= 1.0)
        return;

    vec3 box = vec3(c.size.xx, c.size.y);
    vec4 p = vec4(point.xyz, 1.0);
    vec3 root = vec3(dot(c.cellFromAsmbX, p), dot(c.cellFromAsmbY, p), dot(c.cellFromAsmbZ, p));
    vec3 normal = normalize(vec3(dot(c.cellFromAsmbX.xyz, surface.xyz), dot(c.cellFromAsmbY.xyz, surface.xyz), dot(c.cellFromAsmbZ.xyz, surface.xyz)));
    float heat = textureLod(field, (root + normal) / box, 0.0).z;
    if (Random(life + 3u) > c.spark.x * smoothstep(0.05, 0.6, heat))
        return;

    // Out from the hull, round it with the gas, then ever faster downstream.
    float radius = c.size.z, seconds = age * lasting * period / 68.0;
    vec2 outward = normalize(root.xy - 0.5 * c.size.xx + normal.xy * radius * 0.3 + vec2(1.0e-3, 0.0));
    outward = normalize(outward + 0.8 * (vec2(Random(life + 4u), Random(life + 5u)) - 0.5));
    float drift = mix(0.15, 0.9, Random(life + 6u)), speed = mix(3.0, 9.0, Random(life + 7u));
    float run = speed * seconds + 9.0 * seconds * seconds;
    vec3 at = root + normal * 0.6 + vec3(outward * drift * radius * (1.0 - exp(-2.2 * seconds)), 0.0);
    at.z += run * radius;
    vec3 velocity = normalize(vec3(outward * drift * 2.2 * exp(-2.2 * seconds), speed + 18.0 * seconds));

    float halfLength = radius * c.spark.z * mix(0.05, 0.16, Random(life + 8u)) * (0.5 + min(seconds * 2.0, 1.5));
    float halfWidth = radius * c.spark.w * mix(0.006, 0.014, Random(life + 9u));
    vec4 clip = c.cellToClip * vec4(at, 1.0);
    float leastWidth = 0.6 * max(clip.w, 0.0) / max(c.trail.y, 1.0e-6);
    // Finer than a pixel it gives the light it would give if the picture of a near one were made smaller.
    float dim = min(halfWidth / max(leastWidth, 1.0e-6), 1.0);
    // Never wider than a few pixels either: one that passes right before the camera stays a slim streak, not a blob.
    float mostWidth = (0.0022 / push.pixel.y) * max(clip.w, 0.0) / max(c.trail.y, 1.0e-6);
    halfWidth = max(min(halfWidth, mostWidth), leastWidth);

    // The quad is wide enough for the halo.
    const float HALO = 5.0;
    vec3 from = at - velocity * halfLength - c.camera.xyz, to = at + velocity * halfLength - c.camera.xyz;
    float distance_ = length(at - c.camera.xyz);
    vec2 part;
    if (!Clear(c.cellToClip, HALO * halfWidth, from, to, part))
        return;
    vCell = Corner(from, to, HALO * halfWidth, corner);

    float flicker = mix(0.6, 1.3, textureLod(noiseBlock, vec3(Random(life + 10u), 0.5, c.camera.w * (13.0 / 256.0)), 0.0).r);
    float near = c.hull.w > 0.5 ? 1.0 : smoothstep(0.1 * radius, 0.8 * radius, distance_);
    float brightness = c.spark.y * flicker * near * dim * smoothstep(0.0, 0.06, age) * (1.0 - smoothstep(0.55, 1.0, age));
    gl_Position = c.cellToClip * vec4(c.camera.xyz + vCell, 1.0);
    vPlace = vec3(0.0, 0.0, brightness);
    vShape = vec2(halfWidth, age);
    vFrom = from;
    vTo = to;
}
