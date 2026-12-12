#ifndef SKY_FAWKES_GLOW_BOX_GLSL
#define SKY_FAWKES_GLOW_BOX_GLSL

// Sky Fawkes - the gas of one craft as the drawing samples it (GasField.comp, GasBricks.comp, GasEmitters.comp).
layout(set = 1, binding = 0) uniform sampler3D field;
layout(set = 1, binding = 1) uniform sampler3D bricks;
layout(std430, set = 1, binding = 2) readonly buffer EmitterBuffer { vec4 emitters[]; };

#endif
