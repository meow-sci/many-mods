#ifndef SKY_FAWKES_TUBE_GLSL
#define SKY_FAWKES_TUBE_GLSL

// Sky Fawkes - straight pieces of gas that are round and soft: streamers are many of them, a spark is one. A flat quad
// that is turned to the camera passes for one from the side only, and is a jagged shard where it is seen along its
// length. So the quad here only covers the piece, and each pixel works out what its ray meets. All places are in cells
// from the camera.

const float CLOSEST = 1.15;     // nothing is drawn nearer to the camera than this many half-widths
const float WIDEST = 1.45;      // radians from the middle of a quad to its edge, at most

// Leaves out what is right beside the camera, so that it is never inside a piece. Of a piece that runs past the camera
// the part ahead of it stays: from and to become its ends, part their places along the piece, 0..1.
bool Clear(mat4 toClip, float wide, inout vec3 from, inout vec3 to, out vec2 part)
{
    vec3 piece = to - from, start = from;
    float least = CLOSEST * wide, size2 = max(dot(piece, piece), 1.0e-8);
    float middle = -dot(from, piece) / size2, beside2 = dot(from, from) - middle * middle * size2;
    part = vec2(0.0, 1.0);
    if (beside2 < least * least)
    {
        float cut = sqrt((least * least - beside2) / size2);
        vec3 ahead = vec3(toClip[0].w, toClip[1].w, toClip[2].w);
        if (middle + cut > 0.0 && middle - cut < 1.0)
        {
            if (dot(piece, ahead) > 0.0)
                part.x = middle + cut;
            else
                part.y = middle - cut;
        }
    }
    from = start + part.x * piece;
    to = start + part.y * piece;
    return part.x < part.y;
}

// A corner of the quad that covers a piece: on a plane across the way to it, as large as the two balls at its ends look
// on that plane.
vec3 Corner(vec3 from, vec3 to, float wide, vec2 corner)
{
    vec3 piece = to - from;
    float fromFar = length(from), toFar = length(to);
    vec3 view = from / fromFar + to / toFar;
    view = length(view) > 1.0e-3 ? normalize(view) : normalize(cross(from, abs(from.x) < 0.5 * fromFar ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0)));
    vec3 right = piece - dot(piece, view) * view;
    right = length(right) > 1.0e-3 * length(piece) ? normalize(right) : normalize(cross(view, abs(view.x) < 0.5 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0)));
    vec3 up = cross(view, right);
    // Radians from the middle to the two ends, and the radians that their balls take up.
    vec2 off = atan(vec2(dot(from, right), dot(to, right)), vec2(dot(from, view), dot(to, view)));
    vec2 ball = asin(min(wide / vec2(fromFar, toFar), vec2(1.0)));
    float low = tan(max(min(off.x - ball.x, off.y - ball.y), -WIDEST)), high = tan(min(max(off.x + ball.x, off.y + ball.y), WIDEST));
    vec2 tall = sin(ball) / sqrt(max(cos(off) * cos(off) - sin(ball) * sin(ball), 0.03));
    vec3 ray = view + right * mix(low, high, 0.5 + 0.5 * corner.x) + up * corner.y * max(tall.x, tall.y);
    return ray * (0.5 * (fromFar + toFar));
}

// How far along a ray the scene is.
float SceneHit(mat4 toClip, vec3 camera, vec3 ray, float depth)
{
    vec4 at = toClip * vec4(camera, 1.0), onward = toClip * vec4(ray, 0.0);
    float denominator = onward.z - depth * onward.w;
    float t = depth > 0.0 && abs(denominator) > 1.0e-12 ? (depth * at.w - at.z) / denominator : 0.0;
    return t > 0.0 ? t : 1.0e30;
}

// What a ray meets of a piece.
struct Meeting
{
    vec2 part;          // the part of the piece between the camera and the scene, 0..1 along it
    float closest;      // where the line of the piece comes closest to the ray, along the piece; can be past its ends
    float beside2;      // square of their distance there
    float turned;       // length of the piece as the ray sees it
    float sine;         // the same over its real length: 1 from the side, 0 on its end
    float across;       // the distance with a sign: one side or the other
    float at;           // the closest place that is on the part
    float far;          // how far along the ray that is
    vec3 offset;        // from that place to the ray
};

// False when the scene hides all of it. thin: a length that makes no difference to what is drawn.
bool Meet(vec3 from, vec3 to, vec3 ray, float hit, float thin, out Meeting m)
{
    vec3 piece = to - from;
    float start = dot(from, ray), rise = dot(piece, ray), slope = abs(rise) < 1.0e-5 ? 1.0e-5 : rise;
    vec2 cut = vec2(-start, hit - start) / slope;
    m.part = vec2(max(0.0, min(cut.x, cut.y)), min(1.0, max(cut.x, cut.y)));
    // Square of the distance between the ray and a place s along the piece: turn2 (s - closest)^2 + beside2.
    vec3 turn = cross(piece, ray), away = cross(from, ray);
    float turn2 = dot(turn, turn) + thin * thin;
    m.closest = -dot(away, turn) / turn2;
    m.beside2 = max(dot(away, away) - m.closest * m.closest * turn2, 0.0);
    m.turned = sqrt(turn2);
    m.sine = min(m.turned / max(length(piece), 1.0e-4), 1.0);
    m.across = dot(from, turn) / m.turned;
    m.at = clamp(m.closest, m.part.x, max(m.part.x, m.part.y));
    vec3 place = from + m.at * piece;
    m.far = dot(place, ray);
    m.offset = m.far * ray - place;
    return m.part.x < m.part.y;
}

vec2 Erf(vec2 x)
{
    vec2 a = abs(x), p = 1.0 + a * (0.278393 + a * (0.230389 + a * (0.000972 + a * 0.078108)));
    p *= p;
    return sign(x) * (1.0 - 1.0 / (p * p));
}

// The gas thins out from the middle line like a bell curve of this spread. Its sum along the ray, over that of a piece
// without ends: the shares of neighbouring pieces add up to 1.
vec2 Share(Meeting m, vec2 bell)
{
    vec2 scale = m.turned / (1.41421 * bell);
    return 0.5 * (Erf((m.part.y - m.closest) * scale) - Erf((m.part.x - m.closest) * scale));
}

#endif
