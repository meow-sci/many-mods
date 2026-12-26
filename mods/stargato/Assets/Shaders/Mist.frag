#version 450

layout(push_constant) uniform GatePush {
    mat4 mvp;
    vec4 colorTime;
    vec4 extent; // radii, flow direction, linked
    vec4 eye; // local eye xyz, reveal fraction
} gate;
layout(location = 0) in vec3 coord;
layout(location = 1) flat in vec3 particle;
layout(location = 2) in float height;
layout(location = 3) in vec2 dash;
layout(location = 0) out vec4 color;

float hash(vec2 p) {
    vec3 q = fract(p.xyx * vec3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise(vec2 uv) {
    vec2 p = floor(uv), f = fract(uv);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(p), hash(p + vec2(1,0)), f.x),
               mix(hash(p + vec2(0,1)), hash(p + vec2(1,1)), f.x), f.y);
}

float clouds(vec2 p) {
    mat2 twist = mat2(1.6, 1.2, -1.2, 1.6);
    return .56 * noise(p) + .29 * noise(twist * p) + .15 * noise(twist * twist * p);
}

void main() {
    float t = gate.colorTime.w * gate.extent.z;
    vec3 tint = gate.colorTime.rgb;
    float reveal = gate.eye.w;
    if (particle.x > 2.5) {
        // Half-length is 120% of the bottom half-width (1.2 x 1.2).
        vec2 d = vec2(max(0.0, abs(coord.x) - 1.44), abs(coord.y) - reveal);
        float r = length(d);
        float aa = min(.025, fwidth(coord.y) + .001);
        float core = 1.0 - smoothstep(.009, .016 + aa, r);
        float halo = exp(-r * r * 340.0);
        float fade = 1.0 - smoothstep(.94, 1.0, reveal);
        color = vec4(tint * (4.0 * core + 1.22 * halo) + vec3(.68 * core),
                     max(core, .5 * halo)) * fade;
        return;
    }
    // Interpolate actual local height even across tilted particle billboards.
    if (reveal < 1.0 && abs(height) >= reveal) discard;
    float alpha;
    vec3 light;
    if (particle.x < .5) {
        // Distance to a finite line, in units of the mist radius. Beyond
        // the tip the same hot core and diffuse halo wrap around the cap.
        float tip = 0.0;
        if (gate.extent.z < 0.0)
            tip = max(0.0, abs(fract(dash.x + .5) - .5) - .245) * dash.y;
        // Moving density in circular coordinates has no seam at the top.
        float a = -t * .81;
        vec2 flow = mat2(cos(a), sin(a), -sin(a), cos(a)) * coord.xy;
        vec2 p = flow * 6.0 + vec2(coord.z * 2.8, 2.0 * particle.z);
        float eddy = clouds(p + 1.35 * noise(p * 1.4 + t * .5));
        float d = length(vec2(coord.z + (eddy - .5) * .38, tip));
        float veil = exp(-d * d * 5.2) * (1.0 - smoothstep(.65, 1.0, length(vec2(coord.z, tip))));
        float hot = exp(-d * d * 68.0);
        float wave = smoothstep(.32, .73, eddy);
        alpha = veil * (.07 + .21 * wave) + hot * (.25 + .29 * wave);
        light = tint * (.91 + wave * .92 + hot * 1.45) + vec3(.27 * hot * wave);
    } else {
        float r2 = dot(coord.xy, coord.xy);
        // Fully faded billboards contribute neither color nor depth.
        if (particle.y == 0.0 || r2 > 1.0) discard;
        if (particle.x < 1.5) {
            vec2 p = coord.xy * 2.1 + particle.z * 91.0;
            float density = clouds(p + vec2(noise(p + t * .66), -coord.z * 2.3));
            alpha = particle.y * .32 * (1.0 - smoothstep(.0, 1.0, r2)) * smoothstep(.26, .73, density);
            light = tint * (.53 + density * .77);
        } else {
            alpha = particle.y * (exp(-r2 * 5.5) + .14 * (1.0 - r2));
            light = tint * 4.6 + vec3(1.4 * exp(-r2 * 9.0));
        }
    }
    alpha = min(alpha, 1.0);
    float pulse = gate.extent.w > .5 ? 1.0 : .78 + .22 * sin(t * 3.4);
    color = vec4(light * alpha * pulse, alpha);
}
