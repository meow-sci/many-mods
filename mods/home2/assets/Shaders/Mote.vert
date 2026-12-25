#version 450
#extension GL_GOOGLE_include_directive : require

// HOME2 - specks of dust in a searchlight's beam, one small square each. The first ones are spread over the beam; the others fill a box
// round the camera and stand in the drum's air: one that is left behind comes in again on the other side.
#include "Content/Home2/Spotlight.glsl"

layout(location = 0) out vec2 vCorner;
layout(location = 1) flat out float vLight;

const uint BEAM_MOTES = 1200u;      // sync with SpotlightBeams.BeamMotes
const float NEAR_BOX = 18.0;        // m, twice SpotlightBeams.MotesNearM
const float LEAST_PIXELS = 0.8;     // a smaller speck is drawn this large and weaker...
const vec2 LEAST_LIGHT = vec2(0.14, 0.03); // ...but not by more than this, near by and across the drum, or there would be none to see
const float GAIN = 90.0;

void main()
{
    uint id = uint(gl_InstanceIndex);
    vec4 h = Random(id), g = Random(id + 5000u);
    bool near = id >= BEAM_MOTES;
    // Whole turns in a period of the clock, so that nothing jumps when it starts again.
    vec3 wander = sin(TAU * (beam.look.y * floor(4.0 + 14.0 * g.xyz) + g.zxy));
    vec3 place;
    float size, fade = 1.0;
    if (near)
    {
        vec3 cell = h.xyz * NEAR_BOX + beam.look.y * NEAR_BOX * floor(g.yzx * 17.0 - 8.0) + 0.35 * wander;
        vec3 off = (fract((cell - beam.eye.xyz) / NEAR_BOX) - 0.5) * NEAR_BOX;
        place = beam.eye.xyz + off;
        size = mix(0.0012, 0.006, h.w * h.w * h.w);
        float far = length(off);
        fade = smoothstep(0.15, 0.6, far) * (1.0 - smoothstep(0.35 * NEAR_BOX, 0.5 * NEAR_BOX, far));
    }
    else
    {
        float t = beam.along.w * pow(h.x, 0.7), angle = TAU * h.y;
        vec3 d = beam.along.xyz, u = normalize(cross(d, abs(d.x) < 0.7 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0)));
        place = beam.lamp.xyz + t * d + (beam.lamp.w + beam.eye.w * t) * sqrt(h.z) * (cos(angle) * u + sin(angle) * cross(d, u)) + 1.2 * wander;
        size = mix(0.005, 0.03, h.w * h.w * h.w);
    }

    vec2 shine = Shine(place - beam.lamp.xyz);
    vec4 clip = beam.toClip * vec4(place, 1.0);
    // Flakes turn over and flash.
    float turning = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(TAU * (beam.look.y * floor(90.0 + 200.0 * g.w) + h.w)), 3.0);
    vLight = shine.y * min(3.0 * shine.x, 1.0) * fade * turning * GAIN * Scatter(normalize(place - beam.eye.xyz));
    vCorner = vec2[6](vec2(-1, -1), vec2(1, -1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(-1, 1))[gl_VertexIndex];
    if (vLight < 0.002 || clip.w < 0.05)
    {
        gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
        return;
    }
    float focal = length(vec3(beam.toClip[0].y, beam.toClip[1].y, beam.toClip[2].y));
    float pixels = size * focal / (clip.w * beam.look.w), drawn = clamp(pixels, LEAST_PIXELS, 6.0);
    vLight *= max(min(pixels * pixels / (drawn * drawn), 1.0), mix(LEAST_LIGHT.x, LEAST_LIGHT.y, smoothstep(15.0, 120.0, clip.w)));
    vLight /= 1.0 + vLight / 3.0;
    // The edge of the square is where its glow has faded out.
    // A pixel is as much wider than high in clip space as the view is higher than wide.
    float across = length(vec3(beam.toClip[0].x, beam.toClip[1].x, beam.toClip[2].x)) / focal;
    clip.xy += vCorner * 2.0 * drawn * beam.look.w * vec2(across, 1.0) * clip.w;
    gl_Position = clip;
}
