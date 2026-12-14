#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - marches one craft's gas from the camera to the scene's depth and adds up its glow, at half the view's
// resolution. Behind the box the gas of its last cells runs on downstream, so a trail can be many boxes long.
#include "Content/SkyFawkes/Glow.glsl"
#include "Content/SkyFawkes/GlowBox.glsl"

layout(location = 0) in vec3 vCell;
layout(location = 0) out vec4 outColor;

const float LEAST_GLOW = 0.004;     // dimmer gas is skipped
const float MOST_GLOW = 12.0;        // radiance that ever deeper gas tends to
const float THIN_GLOW = 0.45;       // radiance below which gas fades faster than its depth
const float SIDE_FADE = 7.0;        // cells over which the gas fades out at the sides of the box
const float TAIL_STEP = 0.5;        // body radii a step along the trail is at most
const float BRICK_STEP = 1.5;       // cells a step: longer ones gain nothing from stepping over empty blocks of four
const float FACE_GLOW = 5.5;        // radiance the hot layer is held to, seen from ahead, where it presses less on the hull

const float BANKS = 0.12;           // blocks of noise a body radius: how wide the gas's banks are, seen from ahead
const float BANK_DEPTH = 0.8;       // how deep they are

CraftDraw c;
float even;                         // how much of the streaks gives way to those banks, 0..1

// Where a ray is inside a box from the origin to `size`.
vec2 Span(vec3 origin, vec3 inverse_, vec3 low, vec3 high)
{
    vec3 a = (low - origin) * inverse_, b = (high - origin) * inverse_;
    vec3 lo = min(a, b), hi = max(a, b);
    return vec2(max(max(lo.x, lo.y), max(lo.z, 0.0)), min(hi.x, min(hi.y, hi.z)));
}

// The gas at a place in the box. A craft far away is marched in steps of several cells, a pixel each: it reads the
// field at half or a quarter of its cells across, which holds the mean of what a step passes over. Between two of
// them it reads both, so nothing changes at one distance.
vec4 Gas(vec3 place)
{
    vec2 coarse = c.copies.xy;
    if (coarse.x <= 0.0)
        return textureLod(field, place, 0.0);
    if (coarse.y >= 1.0)
        return textureLod(quarterField, place, 0.0);
    vec4 half_ = textureLod(halfField, place, 0.0);
    if (coarse.x < 1.0)
        return mix(textureLod(field, place, 0.0), half_, coarse.x);
    return coarse.y > 0.0 ? mix(half_, textureLod(quarterField, place, 0.0), coarse.y) : half_;
}

void Add(vec3 p, vec4 f, float stride, inout vec3 glow, inout float through, inout float clear)
{
    float radius = c.size.z;
    // Streaks: noise drawn out along the flow and carried with it. The phase wraps at 32768 radii, a whole number of
    // the block's repeats in each of these.
    float along = p.z / radius - c.camera.w;
    vec2 across = (p.xy - 0.5 * c.size.x) / radius;
    float x = (p.z - c.size.w) / c.wake.w;
    float back = clamp(x, 0.0, 1.0);
    float streak = 0.0;
    if (even < 1.0)
    {
        vec4 broad = texture(noiseBlock, vec3(across * 0.4 + c.streak.y, along * (7.0 / 256.0)));
        vec4 fine = texture(noiseBlock, vec3(across * 0.8 + broad.a * 0.1 + c.streak.y * 1.7, along * (5.0 / 256.0)));
        float filament = 1.0 - abs(2.0 * fine.g - 1.0);
        streak = smoothstep(0.38 + 0.12 * back, 0.72, broad.r * 0.45 + filament * 0.4 + fine.b * 0.15) * 3.4;
    }
    if (even > 0.0)
    {
        // Seen end on: wide, faint banks of gas about the streaks' own mean.
        float bank = texture(noiseBlock, vec3(across * BANKS + c.streak.y, along * (7.0 / 256.0))).r - 0.5;
        streak = mix(streak, (1.86 - 0.54 * back) * (1.0 + BANK_DEPTH * bank), even);
    }

    // The hot layer stays even; the gas behind it breaks into filaments, the more the further back.
    float contrast = c.streak.x * (1.0 - 0.85 * clamp(f.z, 0.0, 1.0));
    float ragged = clamp(contrast + c.trail.x * back, 0.0, 1.0);
    streak = mix(1.0, streak, ragged);

    // The streamers of a long craft keep inside the gas its shock has pushed out (Streamer.vert): its thin outer part
    // would be left beside them as a haze.
    float after = f.y * TrailFade(x) * streak * mix(1.0, smoothstep(0.15, 0.75, f.y), Longer(c));
    // Gas that still is nearly as hot as the layer has its colour, so the one runs into the other without an edge.
    vec3 wakeColor = mix(Cooled(c.wake.rgb, x), c.layer.rgb * (c.wake.r / max(c.layer.r, 1.0e-6)), clamp(f.z, 0.0, 1.0));
    float layerGlow = f.x * mix(1.0, streak, 0.35 * contrast);
    vec3 emission = c.layer.rgb * layerGlow + wakeColor * after;
    float extinction = (0.10 * layerGlow + 0.03 * after) * (3.0 / max(radius * 0.1, 1.0));
    glow += through * emission * stride;
    through *= exp(-extinction * stride);
    // What the gas hides of the scene is set apart from its glow, so it can be made denser without a change of light.
    clear *= exp(-(c.trail.z * layerGlow + c.trail.w * after) * stride);
}

vec3 Heat(float t)
{
    return clamp(vec3(1.5 - abs(4.0 * t - 3.0), 1.5 - abs(4.0 * t - 2.0), 1.5 - abs(4.0 * t - 1.0)), 0.0, 1.0);
}

void main()
{
    c = crafts[push.craft];
    vec3 box = vec3(c.size.xx, c.size.y);
    float tailEnd = c.size.w + c.wake.w;
    vec3 origin = c.camera.xyz;
    vec3 ray = normalize(vCell - origin);
    vec3 inverse_ = 1.0 / mix(ray, vec3(1.0e-7), lessThan(abs(ray), vec3(1.0e-7)));
    vec2 whole = Span(origin, inverse_, vec3(0.0), vec3(box.xy, max(box.z, c.size.w + c.wake.w)));

    // Drawn unculled, so it works with the camera inside; only the far faces march.
    if (whole.y <= whole.x || dot(vCell - origin, ray) < whole.y - 1.0e-3 * (1.0 + whole.y))
        discard;

    // Where the ray meets the scene: clip z and w are linear along it, so depth = z / w solves for the distance.
    // This pixel covers four of the view. It takes the depth of one on a diagonal, the other one in the next pixel, so
    // that at an outline both sides are marched (GlowJoin.frag). On one surface it takes the mean of the two, which is
    // the depth at its own middle: the layer on a heat shield far away is thinner than a pixel, and a ray that ended
    // half a pixel before or behind the hull by turns had it or not, in a checked pattern.
    int odd = (int(gl_FragCoord.x) ^ int(gl_FragCoord.y)) & 1;
    ivec2 pixel = ivec2(gl_FragCoord.xy) * 2, last = textureSize(sceneDepth, 0) - 1;
    float depth = texelFetch(sceneDepth, min(pixel + odd, last), 0).x;
    float other = texelFetch(sceneDepth, min(pixel + 1 - odd, last), 0).x;
    if (abs(other - depth) < 0.02 * max(other, depth))
        depth = 0.5 * (depth + other);
    vec4 at = c.cellToClip * vec4(origin, 1.0), along = c.cellToClip * vec4(ray, 0.0);
    float denominator = along.z - depth * along.w;
    float hit = 1.0e30;
    if (depth > 0.0 && abs(denominator) > 1.0e-12)
    {
        float t = (depth * at.w - at.z) / denominator;
        if (t > 0.0)
            hit = t;
    }

    int mode = int(c.layer.w);
    if (mode > 0)
    {
        // A slice through the middle of the box, for looking at the solution.
        float t = (0.5 * box.x - origin.x) * inverse_.x;
        vec3 p = origin + t * ray;
        if (t < whole.x || t > min(whole.y, hit) || p.z > box.z)
            discard;
        vec4 f = texture(field, p / box);
        if (f.w < 0.5)
            discard;
        outColor = vec4(0.6 * Heat(clamp(mode == 1 ? sqrt(sqrt(max(f.z, 0.0))) : f.y, 0.0, 1.0)), 1.0);
        return;
    }

    bool cabin = c.hull.w > 0.5;
    // The streaks run along the flow. From the side a ray passes through many of them and they even out into flames. From
    // ahead it runs along a single one all the way, which perspective draws as a comb of hard rays round the hull.
    even = cabin ? 0.0 : CameraAhead(c.size, c.camera);

    vec3 glow = vec3(0.0);
    float through = 1.0, clear = 1.0;
    float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));

    // The trail's part of the ray and the box's, whichever the ray meets first.
    float exit_ = box.z - 3.0;
    for (int part = 0; part < 2 && through > 0.02; ++part)
    {
        bool tail = (part == 0) == (ray.z < 0.0);
        vec2 span = tail ? Span(origin, inverse_, vec3(0.0, 0.0, exit_), vec3(box.xy, tailEnd))
                         : Span(origin, inverse_, vec3(0.0), vec3(box.xy, min(exit_, max(tailEnd, c.size.w + 1.0))));
        span.y = min(span.y, hit);
        if (span.y <= span.x)
            continue;

        float stride = c.streak.z;
        if (tail)
        {
            // The trail changes slowly along the flow and fast across it. A ray that looks along it is stepped by what
            // it moves across, up to half a body radius at a time: the same picture in a third of the steps, which is
            // what a view from behind costs.
            stride *= 1.6;
            stride = max(stride, min(stride / max(length(ray.xy), 1.0e-3), TAIL_STEP * c.size.z));
        }
        stride = max(stride, (span.y - span.x) / c.streak.w);
        float t = span.x + jitter * stride;
        for (int i = 0; i < 400 && t < span.y; ++i)
        {
            vec3 p = origin + t * ray;
            vec3 q = p;
            if (tail)
            {
                // The trail wanders, more the further back, and draws from the last cells of the box.
                float x = (p.z - exit_) / c.wake.w;
                vec2 wander = texture(noiseBlock, vec3(0.37, c.streak.y, (p.z / c.size.z - c.camera.w) * (1.0 / 256.0) )).ra - 0.5;
                q.xy += wander * x * c.size.z * 1.6;
                q.z = exit_;
            }

            vec4 f = Gas(q / box);
            vec2 side = smoothstep(vec2(0.0), vec2(SIDE_FADE), min(q.xy, box.xy - q.xy));
            f.xy *= side.x * side.y;
            if (cabin)
                f.xy *= smoothstep(0.5, 1.0, f.w);
            if (f.x + f.y > LEAST_GLOW)
            {
                Add(p, f, stride, glow, through, clear);
                if (through < 0.02)
                    break;
            }
            else if (!tail && stride < BRICK_STEP)
            {
                // Nothing here: step over the rest of the block when it is empty.
                ivec3 brick = ivec3(p * 0.25);
                if (texelFetch(bricks, min(brick, textureSize(bricks, 0) - 1), 0).x < LEAST_GLOW)
                {
                    vec3 wall = (vec3(brick) + step(vec3(0.0), ray)) * 4.0;
                    vec3 leave = (wall - p) * inverse_;
                    float skip = max(min(leave.x, min(leave.y, leave.z)), 0.0);
                    t += ceil(skip / stride) * stride;
                    if (skip > 0.0)
                        continue;
                }
            }
            t += stride;
        }
    }

    // The hull glows where the hot layer presses on it: the gas in its lee is hot as well, but far too thin to heat it.
    float pressed = -1.0;
    if (hit < whole.y && !cabin)
    {
        vec3 p = origin + hit * ray;
        if (p.z < box.z && p.z > 0.0)
        {
            // From the field itself at every distance: how hard the layer presses on the hull is the mean of less in
            // the copies, and the shield of a far craft would be graded another way than a near one's.
            vec4 f = textureLod(field, p / box, 0.0);
            glow += through * c.hull.rgb * clamp(0.8 * sqrt(f.x) + 0.02 * f.z, 0.0, 0.8);
            pressed = f.x;
        }
    }

    // Deep gas rolls off instead of burning out to white, and keeps its hue. Thin gas fades early: the depth of a round
    // body of gas grows steeply from its edge, which would end the glow in a line against the sky.
    float peak = max(glow.r, max(glow.g, glow.b));
    float thin = peak / (peak + THIN_GLOW);
    glow *= thin * MOST_GLOW / (MOST_GLOW + peak);

    // From ahead the layer is seen flat on the hull, all of it far above white: a white disc with an edge. There it
    // goes by its gas on the hull behind it: white-hot where the air is met head on, held to the layer's own colour
    // toward the edge, where the gas has given way, about as bright as the gas beside the hull. Not from the side,
    // where the layer is seen on edge.
    float ahead = smoothstep(0.45, 0.8, ray.z);
    if (pressed >= 0.0 && ahead > 0.0)
    {
        peak = max(glow.r, max(glow.g, glow.b)) / FACE_GLOW;
        peak *= peak;
        glow *= mix(1.0, inversesqrt(sqrt(1.0 + peak * peak)), ahead * (1.0 - smoothstep(0.8, 1.3, pressed)));
    }
    else if (pressed < 0.0 && ahead > 0.0)
    {
        // With the camera ahead of the craft the gas beside the hull is held to the same: or the face ends in a band
        // darker than the gas round it, with the hull's outline between them as a circle.
        ahead *= CameraAhead(c.size, c.camera);
        peak = max(glow.r, max(glow.g, glow.b)) / FACE_GLOW;
        peak *= peak;
        glow *= mix(1.0, inversesqrt(sqrt(1.0 + peak * peak)), ahead);
    }
    outColor = vec4(Lifted(glow, c.hot.w), (1.0 - clear) * thin);
}
