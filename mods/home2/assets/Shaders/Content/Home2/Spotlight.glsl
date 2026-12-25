// HOME2 - what the shaders of a searchlight's beam share. Places and directions are in the drum's frame, in metres, so that the
// dust stands in the drum's air and turns with it.

layout(push_constant) uniform Beam
{
    mat4 toClip;
    vec4 lamp;      // the lamp, w the beam's radius there
    vec4 along;     // its direction, w its length
    vec4 eye;       // the camera, w how much the beam widens in a metre
    vec4 look;      // x brightness where the beam is 1 m in radius, y the dust's clock 0..1, z its colour, w the height of a pixel in clip space
} beam;

layout(set = 0, binding = 0) uniform sampler2D sceneDepth;

const float TAU = 6.2831853;

// Seven bits each (SpotlightBeams.Packed).
vec3 Colour()
{
    uint bits = floatBitsToUint(beam.look.z);
    return vec3((uvec3(bits) >> uvec3(14, 7, 0)) & 127u) / 127.0;
}

const float FORWARD = 0.6 ;         // Henyey-Greenstein: how much of the light dust throws on ahead
const float ALL_ROUND = 0.45;       // the part of it that goes everywhere alike
const float NARROWING = 1.3;        // brightness over radius to the power of minus this. 2 would be real, and hide all but the lamp's end

// Dust far more lights towards a camera that looks into the lamp than away from it.
float Scatter(vec3 ray)
{
    float c = -dot(ray, beam.along.xyz), g = FORWARD;
    return ALL_ROUND + (1.0 - ALL_ROUND) * (1.0 - g * g) * pow(1.0 + g * g - 2.0 * g * c, -1.5);
}

// The light at a place: x is 0 at the beam's edge and 1 in its middle, y how strong the beam is there.
vec2 Shine(vec3 fromLamp)
{
    float far = dot(fromLamp, beam.along.xyz);
    if (far < 0.0 || far > beam.along.w) return vec2(0.0);
    float radius = beam.lamp.w + beam.eye.w * far;
    vec3 aside = fromLamp - far * beam.along.xyz;
    float edge = clamp(1.0 - dot(aside, aside) / (radius * radius), 0.0, 1.0);
    return vec2(edge, beam.look.x * pow(radius, -NARROWING));
}

uint Mix(uint n)
{
    n = (n ^ (n >> 16)) * 0x45d9f3bu;
    n = (n ^ (n >> 16)) * 0x45d9f3bu;
    return n ^ (n >> 16);
}

vec4 Random(uint n)
{
    uvec4 h = uvec4(Mix(n * 4u + 1u), Mix(n * 4u + 2u), Mix(n * 4u + 3u), Mix(n * 4u + 4u));
    return vec4(h >> 8) / 16777216.0;
}
