#ifndef SKY_FAWKES_GLOW_BOX_GLSL
#define SKY_FAWKES_GLOW_BOX_GLSL

#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - the gas of one craft as the drawing samples it (GasField.comp, GasBricks.comp, GasEmitters.comp, GasStreams.comp).
layout(set = 1, binding = 0) uniform sampler3D field;
layout(set = 1, binding = 1) uniform sampler3D bricks;
layout(std430, set = 1, binding = 2) readonly buffer EmitterBuffer { vec4 emitters[]; };
layout(std430, set = 1, binding = 3) readonly buffer StreamBuffer { vec4 streams[]; };

#include "Streams.glsl"

#endif
