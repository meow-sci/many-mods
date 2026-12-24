#ifndef SKY_FAWKES_GAS_GLSL
#define SKY_FAWKES_GAS_GLSL

#extension GL_GOOGLE_include_directive : require

// Sky Fawkes - the gas round one craft, as the compute passes see it.
// A box of cubic cells aligned with the airflow (+z is downstream) holds the state of a compressible gas. Lengths are
// in cells, velocities in flight speeds and densities in free-stream densities, so the state survives a change of
// craft size, speed and air density: those only scale what is drawn.

// Sync with GasPush in src/Rendering/GasPush.cs (tools/check_shaders.py compares them).
layout(push_constant) uniform GasPush
{
    // Rows of a transform from this box's cells (dot(row, vec4(cell, 1))): to the voxel grid for the solid pass, to
    // the cells of another box for the seed pass; for the streams pass from assembly axes (m) to this box's cells. The emitter passes read the first as the voxel grid's origin and cell size,
    // the turn pass all three as the box's axes in assembly axes, with the craft's half extents in cells as w.
    vec4 fromCellX;
    vec4 fromCellY;
    vec4 fromCellZ;
    ivec3 otherCells;       // size of the voxel grid, or of the other box
    uint otherFirst;        // first cell of the craft's voxels, or the other box's current half
    ivec3 dims;
    uint readHalf;          // which half of the state buffer this pass reads; a step writes the other
    float dtOverH;          // time step, in cells of free-stream travel
    float mach;
    float gamma;
    uint flags;             // GAS_FRESH, GAS_COUNT
    float openThreshold;    // a cell less open than this is solid
    float afterglowDecay;   // share of the afterglow lost per cell of free-stream travel
    float middleFrom;       // turn pass (GasTurn.cs): the craft's middle, in cells from the old box's upstream end
    float middleTo;         // and from the new box's
    vec4 turn;              // vector part of the quaternion from the new box's axes to the old's; new cell size over old
} push;

const uint GAS_FRESH = 1u;  // seed pass: start from the free stream, not from another box
const uint GAS_COUNT = 2u;  // gather statistics

layout(set = 0, binding = 0, rgba16f) uniform image3D fieldImage;
layout(set = 0, binding = 1, r32f) uniform image3D brickImage;
// The field at half and at a quarter of its cells across, for drawing a craft far away (GasBricks.comp).
layout(set = 0, binding = 2, rgba16f) uniform image3D halfImage;
layout(set = 0, binding = 3, rgba16f) uniform image3D quarterImage;

// Two halves of one uvec4 a cell: density (float), then halves of temperature, afterglow and velocity.
layout(std430, set = 0, binding = 4) buffer StateBuffer { uvec4 state[]; };

// KSA keeps this many empty voxels on every side of a craft (AeroGeometryVolume.MarginCells). The surface points number
// the voxels without them, so that a craft's strands start where they did before there was a margin.
const int VOXEL_MARGIN = 1;

// Which of a cell's surroundings are solid: bit 0 the cell, bits 1..6 its neighbours (-x +x -y +y -z +z), bits 7..12
// the cells beyond those, in the same order.
layout(std430, set = 0, binding = 5) buffer SolidBuffer { uint solid[]; };

// Surface points the streamers and sparks start from: the pick of each bucket, then two vec4 a point in assembly
// axes (position, 1 when the point exists; normal, a random number).
layout(std430, set = 0, binding = 6) buffer PickBuffer { uint picks[]; };
layout(std430, set = 0, binding = 7) buffer EmitterBuffer { vec4 emitters[]; };

layout(std430, set = 0, binding = 8) buffer StatsBuffer
{
    uint solidCells;
    uint repairedCells;     // updates that were not finite, or of almost no density
    uint maxTemperature;    // 1/1000 of the stagnation temperature
    uint maxDensity;        // 1/1000 of the free-stream density
    uint emitterCount;
    uint quietCells;        // cells of undisturbed air, which a step skips
} stats;

// The paths of the streamers: STREAM_POINTS places a path, in cells; the w of the first is how strongly it is shed, of the
// next three where it last was by the hull, from its first place.
layout(std430, set = 0, binding = 9) buffer StreamBuffer { vec4 streams[]; };

#include "Streams.glsl"

struct Gas
{
    float rho;
    vec3 u;
    float t;                // pressure / density
    float s;                // afterglow: gas that has been through the hot layer, 0 to 1
};

const float RHO_FLOOR = 1.0e-3;

int CellCount() { return push.dims.x * push.dims.y * push.dims.z; }

int CellIndex(ivec3 c) { return (c.z * push.dims.y + c.y) * push.dims.x + c.x; }

// p / rho of the free stream, and of the free stream brought to rest.
float FreeTemperature() { return 1.0 / (push.gamma * push.mach * push.mach); }

float StagnationTemperature() { return FreeTemperature() + 0.5 * (push.gamma - 1.0) / push.gamma; }

Gas FreeStream() { return Gas(1.0, vec3(0.0, 0.0, 1.0), FreeTemperature(), 0.0); }

uvec4 Pack(Gas g)
{
    return uvec4(floatBitsToUint(g.rho), packHalf2x16(vec2(g.t, g.s)), packHalf2x16(g.u.xy), packHalf2x16(vec2(g.u.z, 0.0)));
}

Gas Unpack(uvec4 w)
{
    vec2 ts = unpackHalf2x16(w.y);
    return Gas(uintBitsToFloat(w.x), vec3(unpackHalf2x16(w.z), unpackHalf2x16(w.w).x), ts.x, ts.y);
}

// Upstream of the box is the free stream; past its other faces the gas leaves as it is.
uvec4 LoadWords(ivec3 c, uvec4 free_)
{
    if (c.z < 0)
        return free_;
    c = clamp(c, ivec3(0), push.dims - 1);
    return state[int(push.readHalf) * CellCount() + CellIndex(c)];
}

#endif
