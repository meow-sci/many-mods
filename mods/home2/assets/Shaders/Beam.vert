#version 450
#extension GL_GOOGLE_include_directive : require

// HOME2 - the closed cone round one searchlight's beam, without vertex input: 24 sides of 12 vertices (SpotlightBeams.ConeVertices).
// Only faces turned away from the camera are kept, so every pixel is drawn once, also with the camera inside.
#include "Content/Home2/Spotlight.glsl"

layout(location = 0) out vec3 vPlace;

const int SIDES = 24;
const float BEHIND = 0.3;           // the cone starts this far behind the lamp's glass, m

void main()
{
    int side = gl_VertexIndex / 12, corner = gl_VertexIndex % 12;
    // Two triangles of the side, one of each end: x the side's edge, or 2 for the middle of an end; y the end.
    const ivec2 corners[12] = ivec2[12](ivec2(0, 0), ivec2(1, 0), ivec2(1, 1), ivec2(0, 0), ivec2(1, 1), ivec2(0, 1),
        ivec2(2, 0), ivec2(1, 0), ivec2(0, 0), ivec2(2, 1), ivec2(0, 1), ivec2(1, 1));
    vec3 d = beam.along.xyz;
    vec3 u = normalize(cross(d, abs(d.x) < 0.7 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0))), v = cross(d, u);
    // The round beam lies inside the flat sides.
    float grow = 1.0 / cos(0.5 * TAU / float(SIDES));
    vec2 radius = grow * vec2(beam.lamp.w, beam.lamp.w + beam.eye.w * beam.along.w) + 0.01;

    ivec2 c = corners[corner];
    float angle = TAU * float(side + (c.x & 1)) / float(SIDES), middle = TAU * (float(side) + 0.5) / float(SIDES);
    vec3 place = beam.lamp.xyz + (c.y == 0 ? -BEHIND : beam.along.w) * d
        + (c.x == 2 ? 0.0 : radius[c.y]) * (cos(angle) * u + sin(angle) * v);
    vec3 outward = corner >= 9 ? d : corner >= 6 ? -d
        : normalize((beam.along.w + BEHIND) * (cos(middle) * u + sin(middle) * v) - cos(0.5 * TAU / float(SIDES)) * (radius.y - radius.x) * d);
    vPlace = place;
    gl_Position = dot(outward, place - beam.eye.xyz) > 0.0 ? beam.toClip * vec4(place, 1.0) : vec4(2.0, 2.0, 2.0, 1.0);
}
