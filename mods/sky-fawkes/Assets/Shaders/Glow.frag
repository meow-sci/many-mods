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
const float FACE_GLOW = 5.5;        // radiance the hot layer is held to, seen from ahead, where it presses less on the hull

CraftDraw c;

// Where a ray is inside a box from the origin to `size`.
vec2 Span(vec3 origin, vec3 inverse_, vec3 low, vec3 high)
{
    vec3 a = (low - origin) * inverse_, b = (high - origin) * inverse_;
    vec3 lo = min(a, b), hi = max(a, b);
    return vec2(max(max(lo.x, lo.y), max(lo.z, 0.0)), min(hi.x, min(hi.y, hi.z)));
}

void Add(vec3 p, vec4 f, float stride, inout vec3 glow, inout float through, inout float clear)
{
    float radius = c.size.z;
    // Streaks: noise drawn out along the flow and carried with it. The phase wraps at 32768 radii, a whole number of
    // the block's repeats in each of these.
    float along = p.z / radius - c.camera.w;
    vec2 across = (p.xy - 0.5 * c.size.x) / radius;
    float x = (p.z - c.size.w) / c.wake.w;
    vec4 broad = texture(noiseBlock, vec3(across * 0.4 + c.streak.y, along * (7.0 / 256.0)));
    vec4 fine = texture(noiseBlock, vec3(across * 0.8 + broad.a * 0.1 + c.streak.y * 1.7, along * (5.0 / 256.0)));
    float filament = 1.0 - abs(2.0 * fine.g - 1.0);
    float streak = broad.r * 0.45 + filament * 0.4 + fine.b * 0.15;

    // The hot layer stays even; the gas behind it breaks into filaments, the more the further back.
    float back = clamp(x, 0.0, 1.0);
    float contrast = c.streak.x * (1.0 - 0.85 * clamp(f.z, 0.0, 1.0));
    float ragged = clamp(contrast + c.trail.x * back, 0.0, 1.0);
    streak = mix(1.0, smoothstep(0.38 + 0.12 * back, 0.72, streak) * 3.4, ragged);

    float after = f.y * TrailFade(x) * streak;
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
    ivec2 pixel = ivec2(gl_FragCoord.xy) * 2 + ivec2((int(gl_FragCoord.x) ^ int(gl_FragCoord.y)) & 1);
    float depth = texelFetch(sceneDepth, min(pixel, textureSize(sceneDepth, 0) - 1), 0).x;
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

    vec3 glow = vec3(0.0);
    float through = 1.0, clear = 1.0;
    float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    bool cabin = c.hull.w > 0.5;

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

        float stride = max(c.streak.z * (tail ? 1.6 : 1.0), (span.y - span.x) / c.streak.w);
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

            vec4 f = textureLod(field, q / box, 0.0);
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
            else if (!tail)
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
    outColor = vec4(Lifted(glow, c.hot.w), (1.0 - clear) * thin);
}
