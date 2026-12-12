#version 450
#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - lays the glow marched at half resolution over the view. Where the four half-resolution pixels round a
// pixel saw surfaces at different distances, the one whose distance is nearest this pixel's is taken, so the glow
// keeps the craft's sharp outline.
#include "Content/SkyFawkes/Glow.glsl"

layout(location = 0) out vec4 outColor;

void main()
{
    ivec2 pixel = ivec2(gl_FragCoord.xy), size = textureSize(sceneDepth, 0), last = (size + 1) / 2 - 1;
    float depth = texelFetch(sceneDepth, pixel, 0).x;
    vec2 place = gl_FragCoord.xy * 0.5 - 0.5;
    ivec2 base = ivec2(floor(place));
    vec2 f = place - vec2(base);

    vec4 blend = vec4(0.0), nearest = vec4(0.0);
    float least = 1.0e30, most = 0.0;
    for (int i = 0; i < 4; ++i)
    {
        ivec2 o = ivec2(i & 1, i >> 1), h = clamp(base + o, ivec2(0), last);
        ivec2 full = min(h * 2 + ivec2((h.x ^ h.y) & 1), size - 1);
        float other = texelFetch(sceneDepth, full, 0).x;
        float apart = abs(other - depth) / max(max(other, depth), 1.0e-12);
        vec4 g = texelFetch(halfGlow, h, 0);
        vec2 w = mix(1.0 - f, f, vec2(o));
        blend += g * w.x * w.y;
        if (apart < least)
        {
            least = apart;
            nearest = g;
        }
        most = max(most, apart);
    }

    outColor = most > 0.08 ? nearest : blend;
    if (outColor.a <= 0.0 && max(outColor.r, max(outColor.g, outColor.b)) <= 0.0)
        discard;
}
