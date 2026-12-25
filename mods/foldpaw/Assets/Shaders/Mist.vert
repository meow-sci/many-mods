#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent; // radii, flow direction, linked
    vec4 eye;
} gate;
layout(location = 0) out vec3 coord;
layout(location = 1) flat out vec3 particle; // family, lifetime fade, seed
const float tau = 6.28318530718;

float random(float x) {
    return fract(sin(x * 13.134 + 5.319) * 4175.139);
}

void main() {
    vec2 radii = gate.extent.xy;
    float time = gate.colorTime.w;
    float spin = gate.extent.z;
    int id = gl_InstanceIndex;
    vec3 pos;
    if (id < 7) {
        // Cross the tube on seven different diameters. Sweep them about the
        // ellipse so the ring has thickness even when viewed edge-on.
        float theta = tau * float(gl_VertexIndex / 2) / 128.0;
        vec2 unit = vec2(cos(theta), sin(theta));
        vec2 normal = normalize(unit / radii);
        float roll = float(id) * tau / 14.0;
        float side = float(gl_VertexIndex & 1) * 2.0 - 1.0;
        float lift = .008 * sin(9.0 * theta - spin * time * 3.2)
                   + .006 * sin(16.0 * theta + spin * time * 2.3);
        vec3 axis = vec3(normal * cos(roll), sin(roll));
        pos = vec3(radii * unit + normal * lift, .014 * sin(theta * 6.0 + time * spin))
            + axis * side * .165;
        coord = vec3(unit, side);
        particle = vec3(0, 1, float(id) / 7.0);
    } else {
        // Plumes and embers share a toroidal emitter, each on its own clock.
        bool smoke = id < 119;
        float seed = float(id) + spin * 53.0;
        float r = random(seed + 21.0), s = random(seed + 45.0);
        float age = fract(random(seed) + time * mix(.42, .83, r) * (smoke ? 1.0 : 1.72));
        float theta = tau * random(seed + 63.0) + spin * (time * .44 + age * (.18 + s * .66));
        vec2 unit = vec2(cos(theta), sin(theta));
        float roll = tau * random(seed + 87.0) + age * spin * 1.9;
        vec3 radial = vec3(normalize(unit / radii), 0);
        vec3 drift = radial * (.38 + .62 * cos(roll)) + vec3(0, 0, sin(roll) * .76);
        pos = vec3(unit * radii, 0) + drift * (.025 + age * mix(.11, .32, s));
        pos.y += age * age * (smoke ? .155 : .086);

        vec3 view = normalize(gate.eye.xyz - pos);
        vec3 tangent = vec3(-unit.y * radii.x, unit.x * radii.y, 0);
        vec3 shortAxis = cross(view, tangent);
        if (dot(shortAxis, shortAxis) < .0001) shortAxis = cross(view, vec3(0,0,1));
        shortAxis = normalize(shortAxis);
        vec3 longAxis = cross(shortAxis, view);
        vec2 uv = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1) * 2.0 - 1.0;
        float size = smoke ? (.055 + age * .105) * (1.0 + .54 * r) : mix(.004, .013, r);
        pos += size * (shortAxis * uv.x + longAxis * uv.y * (smoke ? 1.28 : 1.0 + 1.8 * s));
        coord = vec3(uv, age);
        particle = vec3(smoke ? 1 : 2, smoothstep(0.0, .13, age) * (1.0 - smoothstep(.32, 1.0, age)), s);
    }
    gl_Position = gate.mvp * vec4(pos, 1);
}
