#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - lays the glow marched at half resolution over the view. A pixel takes the mean of the nine half-resolution
// pixels round it that saw a surface about as far away as its own: the mean hides the grain of the march, and leaving
// out the others keeps the craft's sharp outline.
#include "Content/SkyFawkes/Glow.glsl"

layout(location = 0) out vec4 outColor;

void main()
{
    ivec2 pixel = ivec2(gl_FragCoord.xy), size = textureSize(sceneDepth, 0), last = (size + 1) / 2 - 1;
    float depth = texelFetch(sceneDepth, pixel, 0).x;
    vec2 place = gl_FragCoord.xy * 0.5 - 0.5;
    ivec2 middle = ivec2(round(place));

    vec4 sum = vec4(0.0), nearest = vec4(0.0);
    float weights = 0.0, least = 1.0e30;
    for (int i = 0; i < 9; ++i)
    {
        ivec2 h = middle + ivec2(i % 3, i / 3) - 1;
        // A quadratic spline of the distance: smooth, and 0 where the ninth pixel comes in.
        vec2 d = abs(vec2(h) - place);
        vec2 w = mix(0.5 * (1.5 - d) * (1.5 - d), 0.75 - d * d, lessThan(d, vec2(0.5)));
        h = clamp(h, ivec2(0), last);
        ivec2 full = min(h * 2 + ivec2((h.x ^ h.y) & 1), size - 1);
        float other = texelFetch(sceneDepth, full, 0).x;
        float apart = abs(other - depth) / max(max(other, depth), 1.0e-12);
        vec4 g = texelFetch(halfGlow, h, 0);
        float weight = w.x * w.y * (1.0 - smoothstep(0.02, 0.08, apart));
        sum += g * weight;
        weights += weight;
        if (apart < least)
        {
            least = apart;
            nearest = g;
        }
    }

    outColor = weights > 0.02 ? sum / weights : nearest;
    if (outColor.a <= 0.0 && max(outColor.r, max(outColor.g, outColor.b)) <= 0.0)
        discard;
}
