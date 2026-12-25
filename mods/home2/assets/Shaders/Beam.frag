#version 450
#extension GL_GOOGLE_include_directive : require

// HOME2 - adds up the lit dust along one ray through a searchlight's beam, from the camera to the scene.
#include "Content/Home2/Spotlight.glsl"

layout(location = 0) in vec3 vPlace;
layout(location = 0) out vec4 oColour;

const int STEPS = 14;
const float BURNT = 1.2;            // what the brightest dust comes to: deep light rolls off to it
const float GLASS = 8.0;           // the lamp's glass, looked at straight
const int LATTICE = 32;             // the noise repeats after this many cells: with the drift in whole lattices, so does the clock
const float SWIRL = 6.5, WISP = 1.7;// sizes of the clouds, m

float Corner(ivec3 c)
{
    uvec3 k = uvec3(c & (LATTICE - 1));
    return float(Mix(k.x + (k.y << 5) + (k.z << 10)) >> 8) / 16777216.0;
}

float Noise(vec3 p)
{
    ivec3 c = ivec3(floor(p));
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 low = vec4(Corner(c), Corner(c + ivec3(1, 0, 0)), Corner(c + ivec3(0, 1, 0)), Corner(c + ivec3(1, 1, 0)));
    vec4 high = vec4(Corner(c + ivec3(0, 0, 1)), Corner(c + ivec3(1, 0, 1)), Corner(c + ivec3(0, 1, 1)), Corner(c + ivec3(1, 1, 1)));
    vec4 z = mix(low, high, f.z);
    vec2 y = mix(z.xy, z.zw, f.y);
    return mix(y.x, y.y, f.x);
}

// Clouds of dust that drift and curl. 1 on average.
float Dust(vec3 place)
{
    float drift = beam.look.y * float(LATTICE);
    float swirl = Noise(place / SWIRL + drift * vec3(1.0, 1.0, -1.0));
    float wisp = Noise(place / WISP + drift * vec3(-2.0, 3.0, 2.0) + 2.5 * swirl);
    float dust = smoothstep(0.3, 0.75, 0.55 * swirl + 0.45 * wisp);
    return 0.35 + 1.7 * dust * dust;
}

// How far along the ray the scene is: clip z and w are linear along it, and depth = z / w.
float SceneAt(vec3 ray)
{
    float depth = texelFetch(sceneDepth, ivec2(gl_FragCoord.xy), 0).x;
    vec4 at = beam.toClip * vec4(beam.eye.xyz, 1.0), onward = beam.toClip * vec4(ray, 0.0);
    float below = onward.z - depth * onward.w;
    float t = depth > 0.0 && abs(below) > 1.0e-12 ? (depth * at.w - at.z) / below : 0.0;
    return t > 0.0 ? t : 1.0e9;
}

void main()
{
    vec3 ray = normalize(vPlace - beam.eye.xyz), d = beam.along.xyz, eye = beam.eye.xyz - beam.lamp.xyz;
    float scene = SceneAt(ray);
    float dRay = dot(ray, d);
    vec3 aRay = ray - dRay * d;
    float turned = dot(aRay, aRay);

    // Work from where the ray passes closest to the beam's middle: from the camera, far away, floats lose the thin beam.
    float start = clamp(-dot(eye - dot(eye, d) * d, aRay) / max(turned, 1.0e-6), 0.0, 5000.0);
    vec3 from = eye + start * ray;
    float dFrom = dot(from, d);
    vec3 aFrom = from - dFrom * d;

    // Between the planes of the lamp and of the beam's end...
    float a0 = -start, a1 = scene - start;
    if (abs(dRay) > 1.0e-6)
    {
        vec2 ends = (vec2(0.0, beam.along.w) - dFrom) / dRay;
        a0 = max(a0, min(ends.x, ends.y));
        a1 = min(a1, max(ends.x, ends.y));
    }
    // ...and inside the cone: a s^2 + 2 b s + c < 0.
    float k = beam.eye.w, radius = beam.lamp.w + k * dFrom;
    float a = turned - k * k * dRay * dRay, b = dot(aFrom, aRay) - k * dRay * radius, c = dot(aFrom, aFrom) - radius * radius;
    if (abs(a) < 1.0e-7) a = a < 0.0 ? -1.0e-7 : 1.0e-7;
    float root = b * b - a * c;
    if (a > 0.0)
    {
        if (root <= 0.0) discard;
        root = sqrt(root);
        a0 = max(a0, (-b - root) / a);
        a1 = min(a1, (-b + root) / a);
    }
    else if (root > 0.0)
    {
        // Along the beam: the ray leaves it, or comes into it, only once; the other root is in the cone's mirror image.
        root = sqrt(root);
        float first = (-b + root) / a, second = (-b - root) / a;
        if (first > a0) a1 = min(a1, first);
        else a0 = max(a0, second);
    }

    float light = 0.0;
    float length_ = a1 - a0;
    if (length_ > 0.0)
    {
        // Along a long way through it, more steps near the camera, where the clouds are large.
        float bend = 1.0 + smoothstep(12.0, 60.0, length_);
        float offset = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
        for (int i = 0; i < STEPS; i++)
        {
            float u = (float(i) + offset) / float(STEPS);
            vec3 place = from + (a0 + length_ * pow(u, bend)) * ray;
            vec2 shine = Shine(place);
            light += shine.x * shine.x * shine.y * bend * pow(u, bend - 1.0) * Dust(place + beam.lamp.xyz);
        }
        light *= length_ / float(STEPS) * Scatter(ray);
        light /= 1.0 + light / BURNT;
    }

    // The lamp's glass, from in front.
    if (dRay < 0.0)
    {
        float s = -dFrom / dRay;
        vec3 at = aFrom + s * aRay;
        float glass = clamp(1.0 - dot(at, at) / (beam.lamp.w * beam.lamp.w), 0.0, 1.0);
        if (s + start < scene) light += GLASS * sqrt(glass) * (0.04 + 0.96 * pow(-dRay, 24.0));
    }
    oColour = vec4(Colour() * light, 0.0);
}
