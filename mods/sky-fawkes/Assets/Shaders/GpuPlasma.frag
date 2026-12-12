#version 450

// EXPERIMENT: marches the GPU flow's texture from the camera to the scene's depth and adds up its glow.

layout(push_constant) uniform DrawPush
{
    mat4 cellToClip;
    vec4 cameraCell;
    vec4 shock;
    vec4 wake;
    vec4 tuning;
} push;

layout(set = 0, binding = 0) uniform sampler3D field;
layout(set = 0, binding = 1) uniform sampler2D sceneDepth;

layout(location = 0) in vec3 vCell;
layout(location = 0) out vec4 outColor;

float Hash(vec3 p)
{
    p = fract(p * 0.3183099 + 0.1);
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float Noise(vec3 p)
{
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(Hash(i), Hash(i + vec3(1, 0, 0)), f.x), mix(Hash(i + vec3(0, 1, 0)), Hash(i + vec3(1, 1, 0)), f.x), f.y),
        mix(mix(Hash(i + vec3(0, 0, 1)), Hash(i + vec3(1, 0, 1)), f.x), mix(Hash(i + vec3(0, 1, 1)), Hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

vec3 Heat(float t)
{
    return clamp(vec3(1.5 - abs(4.0 * t - 3.0), 1.5 - abs(4.0 * t - 2.0), 1.5 - abs(4.0 * t - 1.0)), 0.0, 1.0);
}

void main()
{
    vec3 dims = vec3(textureSize(field, 0));
    vec3 origin = push.cameraCell.xyz;
    vec3 ray = normalize(vCell - origin);
    vec3 inv = 1.0 / mix(ray, vec3(1e-7), lessThan(abs(ray), vec3(1e-7)));
    vec3 a = -origin * inv, b = (dims - origin) * inv;
    vec3 lo = min(a, b), hi = max(a, b);
    float enter = max(max(lo.x, lo.y), max(lo.z, 0.0));
    float leave = min(hi.x, min(hi.y, hi.z));

    // The box is drawn unculled, so it works with the camera inside; only its far faces march.
    if (leave <= enter || dot(vCell - origin, ray) < leave - 1e-3 * (1.0 + leave))
        discard;

    // Where the ray meets the scene: clip z and w are linear along it, so depth = z / w solves for the distance.
    float depth = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).x;
    vec4 at = push.cellToClip * vec4(origin, 1.0), along = push.cellToClip * vec4(ray, 0.0);
    float denominator = along.z - depth * along.w;
    if (depth > 0.0 && abs(denominator) > 1e-12)
    {
        float hit = (depth * at.w - at.z) / denominator;
        if (hit > 0.0)
            leave = min(leave, hit);
    }
    if (leave <= enter)
        discard;

    int mode = int(push.wake.w);
    if (mode > 0)
    {
        // A slice through the middle of the box, for looking at the solution.
        float t = (0.5 * dims.x - origin.x) * inv.x;
        if (t < enter || t > leave)
            discard;
        vec4 f = texture(field, (origin + t * ray) / dims);
        if (f.w < 0.5)
            discard;
        outColor = vec4(mode == 1 ? Heat(clamp(f.x, 0.0, 1.0)) : Heat(clamp(log2(max(f.y, 0.0156)) / 9.0 + 0.6667, 0.0, 1.0)), 1.0);
        outColor.rgb *= 0.6;
        return;
    }

    float stride = max(push.tuning.x, (leave - enter) / push.tuning.y);
    float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    float layer = 1.0 / push.shock.w;
    vec3 glow = vec3(0.0);
    float through = 1.0;
    for (float t = enter + jitter * stride; t < leave; t += stride)
    {
        vec3 p = origin + t * ray;
        vec4 f = texture(field, p / dims);
        float hot = f.x * f.x;
        hot *= hot;                             // radiance rises steeply with temperature
        float shockGlow = hot * pow(min(f.y, 8.0) / 6.0, 1.2);
        float after = f.z * f.z * sqrt(clamp(f.y, 0.0, 4.0)) * (1.0 - hot);
        if (shockGlow + after < 1e-4)
            continue;

        // Streaks: noise drawn out along the flow and carried with it.
        vec3 q = vec3(p.xy * 0.35, (p.z - push.cameraCell.w) * 0.06) + push.tuning.w;
        float streak = Noise(q) * 0.65 + Noise(q * vec3(2.3, 2.3, 2.0) + 7.1) * 0.35;
        float contrast = push.tuning.z * smoothstep(0.02, 0.4, 1.0 - hot);
        streak = mix(1.0, smoothstep(0.25, 0.75, streak) * 1.8, contrast);

        vec3 emission = (push.shock.rgb * shockGlow * 4.0 + push.wake.rgb * after * streak * 0.6) * layer;
        float extinction = (0.25 * shockGlow + 0.04 * after * streak) * layer;
        glow += through * emission * stride;
        through *= exp(-extinction * stride);
        if (through < 0.02)
            break;
    }

    outColor = vec4(glow, 1.0 - through);
}
