#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent; // radii, flow direction, linked
    vec4 eye; // local eye xyz, reveal fraction
} gate;
layout(location = 0) out vec3 coord;
layout(location = 1) flat out vec3 particle; // family, lifetime fade, seed
layout(location = 2) out float height;
layout(location = 3) out vec2 dash; // phase and metres per period in tube radii
const float fx = .8;
const float radius = .165 * fx;
const float halfDash = .245;
const float tau = 6.28318530718;

float random(float x) {
    return fract(sin(x * 13.134 + 5.319) * 4175.139);
}

// One lap, with a vertex exactly at every corner of each tube slice.
vec2 perimeter(float lap, out vec2 normal) {
    float u = fract(lap) * 4.0;
    float f = fract(u) * 2.0 - 1.0;
    vec2 p = u < 1.0 ? vec2(-f, 1) : u < 2.0 ? vec2(-1, -f)
           : u < 3.0 ? vec2(f, -1) : vec2(1, f);
    p.x *= 1.1 - .1 * p.y;
    float slope = .1 * gate.extent.x / gate.extent.y;
    vec2 side = normalize(vec2(sign(p.x), slope));
    normal = abs(p.y) < 1.0 ? side : vec2(0, p.y);
    if (f == -1.0) normal = normalize(side + vec2(0, p.y));
    return p * gate.extent.xy;
}

// Corners are at integer phases. Keep the cap round in metres on
// all four sides, including when the player resizes a gate.
vec2 pattern(float lap) {
    float edge = lap * 4.0;
    float phase = 3.0 * edge + clamp(edge - 1.0, 0.0, 1.0) + max(edge - 3.0, 0.0);
    float period = edge < 1.0 || edge == 4.0 ? 2.0 * gate.extent.x / 3.0
                 : edge >= 2.0 && edge < 3.0 ? 2.4 * gate.extent.x / 3.0
                 : length(vec2(.2 * gate.extent.x, 2.0 * gate.extent.y)) / 4.0;
    return vec2(phase, period / radius);
}

void main() {
    vec2 radii = gate.extent.xy;
    float time = gate.colorTime.w;
    float spin = gate.extent.z;
    int id = gl_InstanceIndex;
    vec3 pos;
    dash = vec2(0);
    if (id == 327) {
        // Both scan lines share a single distance field so they merge at the centre.
        vec2 uv = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1) * 2.0 - 1.0;
        pos = vec3(uv * vec2(1.56, gate.eye.w + .13) * radii, .003);
        coord = vec3(pos.xy / radii, 0);
        particle = vec3(3, 1, 0);
    } else if (id < 7) {
        float lap = float(gl_VertexIndex / 2) / 128.0;
        if (spin < 0.0) dash = pattern(lap);
        float theta = tau * lap;
        vec2 unit = vec2(cos(theta), sin(theta));
        vec2 normal;
        vec2 rim = perimeter(lap, normal);
        float roll = float(id) * tau / 14.0;
        float side = float(gl_VertexIndex & 1) * 2.0 - 1.0;
        float lift = .008 * sin(9.0 * theta - spin * time * 3.2)
                   + .006 * sin(16.0 * theta + spin * time * 2.3);
        vec3 axis = vec3(normal * cos(roll), sin(roll));
        pos = vec3(rim + normal * lift * fx, fx * .014 * sin(theta * 6.0 + time * spin))
            + axis * side * radius;
        coord = vec3(unit, side);
        particle = vec3(0, 1, float(id) / 7.0);
    } else {
        // Plumes and embers follow the trapezoid, each on its own clock.
        bool smoke = id < 119;
        float seed = float(id) + spin * 53.0;
        float r = random(seed + 21.0), s = random(seed + 45.0);
        float age = fract(random(seed) + time * mix(.42, .83, r) * (smoke ? 1.0 : 1.72));
        float theta = tau * random(seed + 63.0) + spin * (time * .44 + age * (.18 + s * .66));
        vec2 normal;
        vec2 rim = perimeter(theta / tau, normal);
        float roll = tau * random(seed + 87.0) + age * spin * 1.9;
        vec3 radial = vec3(normal, 0);
        vec3 drift = radial * (.38 + .62 * cos(roll)) + vec3(0, 0, sin(roll) * .76);
        pos = vec3(rim, 0) + drift * fx * (.025 + age * mix(.11, .32, s));
        pos.y += fx * age * age * (smoke ? .155 : .086);

        vec3 view = normalize(gate.eye.xyz - pos);
        vec3 tangent = vec3(-normal.y, normal.x, 0);
        vec3 shortAxis = cross(view, tangent);
        if (dot(shortAxis, shortAxis) < .0001) shortAxis = cross(view, vec3(0,0,1));
        shortAxis = normalize(shortAxis);
        vec3 longAxis = cross(shortAxis, view);
        vec2 uv = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1) * 2.0 - 1.0;
        float size = smoke ? (.055 + age * .105) * (1.0 + .54 * r) : mix(.004, .013, r);
        pos += fx * size * (shortAxis * uv.x + longAxis * uv.y * (smoke ? 1.28 : 1.0 + 1.8 * s));
        coord = vec3(uv, age);
        float fade = smoothstep(0.0, .13, age) * (1.0 - smoothstep(.32, 1.0, age));
        if (spin < 0.0) {
            float phase = pattern(fract(theta / tau)).x;
            fade *= 1.0 - smoothstep(halfDash, halfDash + .12, abs(fract(phase + .5) - .5));
        }
        particle = vec3(smoke ? 1 : 2, fade, s);
    }
    height = pos.y / radii.y;
    gl_Position = gate.mvp * vec4(pos, 1);
}
