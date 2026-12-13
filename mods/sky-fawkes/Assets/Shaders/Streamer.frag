#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - streamers: additive radiance, white-hot at the root, cooling through the trail's colour. Each is a
// strand broken into filaments, in a soft plume that runs into its neighbours' and shares one pattern of wisps with
// them. One straight piece at a time: the gas thins out from its middle line like a bell curve, and the sum of that
// along a ray is known. The sums of neighbouring pieces add up to that of the whole streamer, so no joint shows, and no
// piece has an edge from any side.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/Tube.glsl"

// Sync with Streamer.vert.
layout(location = 0) centroid in vec3 vCell;
layout(location = 1) flat in vec4 vFrom;
layout(location = 2) flat in vec4 vTo;
layout(location = 3) flat in vec4 vWidth;
layout(location = 4) flat in vec4 vBright;
layout(location = 5) flat in vec4 vStreamer;
layout(location = 6) flat in vec2 vRoot;
layout(location = 0) out vec4 outColor;

// Spread of the bell curves over the half-widths, so that they end there.
const vec2 BELL = vec2(0.46, 0.42);
// Seen on its end a streamer is as deep as it is long. It gets no brighter than this many times one seen from the side.
const float MOST_DEPTH = 2.0;
// And from dead ahead or dead behind this much of that, or all of them together would cover the glow of the craft.
const float ON_END = 0.3;

void main()
{
    CraftDraw c = crafts[push.craft];
    vec3 ray = normalize(vCell);
    ivec2 pixel = ivec2(gl_FragCoord.xy);
    if (push.layer == 1u)
        pixel = min(pixel * 2 + ivec2((pixel.x ^ pixel.y) & 1), textureSize(sceneDepth, 0) - 1);    // as in Glow.frag
    float depth = texelFetch(sceneDepth, pixel, 0).x, hit = SceneHit(c.cellToClip, c.camera.xyz, ray, depth);
    Meeting m;
    if (!Meet(vFrom.xyz, vTo.xyz, ray, hit, 0.05 * BELL.x * min(vWidth.x, vWidth.z), m))
        discard;
    float s = m.at, sine = m.sine;
    vec2 width = mix(vWidth.xy, vWidth.zw, s), bell = BELL * width;
    float edge = length(m.offset) / width.y;
    if (edge >= 1.0)
        discard;

    // The gas along the ray if the piece went on both ways, and the share of it that is this piece's.
    vec2 gas = exp(-0.5 * m.beside2 / (bell * bell)), share = Share(m, bell);
    gas *= mix(ON_END, 1.0, smoothstep(0.0, 0.35, sine)) / max(sine, 1.0 / MOST_DEPTH);
    // Softly out at the edge of the quad, at the surfaces it touches and right beside the camera.
    float radius = c.size.z, near = length(m.far * ray - m.offset);
    gas *= 1.0 - smoothstep(0.45, 1.0, edge);
    gas *= smoothstep(vec2(0.0), bell, vec2(hit - m.far));
    gas *= c.hull.w > 0.5 ? smoothstep(1.0, 1.5, near / vStreamer.w) : smoothstep(1.0, 3.5, near / vStreamer.w) * smoothstep(0.12, 1.1, near / radius);

    float own = vStreamer.x, behind = mix(vFrom.w, vTo.w, s), t = sqrt(clamp(behind / vStreamer.z, 0.0, 1.0));
    float across = m.across / radius, along = behind - c.camera.w * mix(0.95, 1.05, own);
    // Each streamer has its own speed, so its pattern repeats at its own phase: the block is read at whole repeats only.
    // The strands are as fine in a wide streamer as in a narrow one, and it loses the outer ones as it narrows.
    vec4 n = textureLod(noiseBlock, vec3(across * 0.45 + own * 3.0, vStreamer.y * 5.0, along * (9.0 / 256.0)), 0.0);
    // Along the flow a ray passes through much of the pattern, which evens out.
    float seen = smoothstep(0.05, 0.4, sine);
    float filament = 1.0 - abs(2.0 * n.g - 1.0);
    float pattern = mix(1.0, smoothstep(0.2, 0.75, filament * 0.6 + n.r * 0.5) * 1.9, c.streak.x * smoothstep(0.0, 0.12, t) * seen);
    // It frays toward its end.
    pattern *= smoothstep(0.75 * t * t, 0.75 * t * t + 0.3, n.b * 0.5 + n.r * 0.5);
    // The wisps of the plume: fine ones drawn out along the flow, in denser and thinner banks of gas. By its root, and
    // not by where it has got to, so that the wisps run along the flow wherever that turns.
    vec2 place = vRoot + m.offset.xy / radius;
    float carried = behind - c.camera.w;
    vec4 fine = textureLod(noiseBlock, vec3(place * (0.3 / c.ribbon.z), carried * (6.0 / 256.0)), 0.0);
    vec2 bank = textureLod(noiseBlock, vec3(place * (0.1 / c.ribbon.z) + c.streak.y * 5.1, carried * (3.0 / 256.0)), 0.0).ra;
    float wisps = mix(1.0, 0.3 + 1.4 * smoothstep(0.25, 0.75, 0.55 * fine.g + 0.45 * fine.r), c.streak.x * seen);
    wisps *= max(1.0 + min(c.ribbon.y, 2.0) * 1.6 * (0.6 * bank.x + 0.4 * bank.y - 0.5), 0.0);
    wisps *= smoothstep(0.75 * t * t, 0.75 * t * t + 0.4, fine.r);
    // Far away the filaments are finer than a pixel and would break the trail up into dashes.
    pattern = mix(0.7, pattern, 1.0 / max(c.hot.w, 1.0));
    wisps = mix(0.8, wisps, 1.0 / max(c.hot.w, 1.0));

    // Each comes out of the glow at the craft's edge over its own distance, from the glow's own colour, so that the
    // roots never line up into an edge.
    float straight = smoothstep(0.5, 4.0, behind / c.ribbon.z);
    // In the bend round the edge of the craft it would pile up before the glow there when seen from straight behind.
    gas *= mix(smoothstep(0.1, 0.6, sine), 1.0, straight);
    float risen = behind / min(c.ribbon.z * mix(0.5, 2.0, vStreamer.y), 0.45 * vStreamer.z);
    // The plume is the same all round the craft: it comes out of the glow at the edge at once and cools evenly.
    float even = behind / c.ribbon.z;
    vec2 fade = vec2(smoothstep(0.05, 1.2, risen), smoothstep(0.0, 0.5, even) * (1.0 + 0.6 * exp(-even / 0.6))) * exp(-2.2 * t) * (1.0 - t);
    vec3 strand = mix(c.hot.rgb, c.cool.rgb, smoothstep(0.0, 1.0, 0.7 * risen));
    vec3 plume = mix(c.hot.rgb, c.cool.rgb, smoothstep(0.0, 1.0, 0.45 * even));
    vec2 whole = fade * gas * vec2(pattern, wisps) * mix(vBright.xy, vBright.zw, s);
    float glow = whole.x + whole.y;
    vec3 color = (strand * whole.x + plume * whole.y) / max(glow, 1.0e-6);
    // Where two pieces meet one hides part of the other. So each gives of the whole glow what it covers of what the whole
    // would cover: one over the other is then exactly as bright as a single piece.
    float covers = 1.0 - exp(-c.streamer.w * dot(whole, share)), all_ = 1.0 - exp(-c.streamer.w * glow);
    float part = all_ > 1.0e-3 ? covers / all_ : dot(whole, share) / max(glow, 1.0e-6);
    outColor = vec4(Lifted(Cooled(color, t * 0.9) * (glow * part), c.hot.w), covers);
}
