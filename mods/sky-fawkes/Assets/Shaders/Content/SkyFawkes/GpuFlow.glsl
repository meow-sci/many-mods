#ifndef SKY_FAWKES_GPU_FLOW_GLSL
#define SKY_FAWKES_GPU_FLOW_GLSL

// EXPERIMENT (docs/experiments/gpu-volumetric.md): the compute side of the GPU re-entry flow.
// A box of cubic cells aligned with the flow (+z is downstream) holds the state of a compressible gas. Lengths are in
// cells, velocity in flight speeds and density in free-stream densities, so the state survives a change of craft size,
// speed and air density: those only scale what is drawn.

// Sync with GpuPlasma.ComputePush.
layout(push_constant) uniform FlowPush
{
    vec4 voxelFromCellX;    // voxel-grid coordinates of a flow cell: dot(row, vec4(cell + 0.5, 1))
    vec4 voxelFromCellY;
    vec4 voxelFromCellZ;
    ivec3 voxelCells;
    uint firstFractionsCell;
    ivec3 dims;
    uint readHalf;          // which half of the state buffer this step reads; it writes the other
    float dtOverH;          // time step in cells of free-stream travel
    float mach;
    float gamma;
    uint flags;             // 1: gather statistics
    float openThreshold;    // a cell less open than this is solid
    float scalarDecay;      // share of the afterglow lost per unit of time (cells of free-stream travel)
    float order;            // 0: first order, 1: second order (MUSCL, minmod)
    float unused0;
} push;

layout(set = 0, binding = 0, rgba16f) uniform image3D fieldImage;
layout(set = 0, binding = 1, r32f) uniform image3D maskImage;

// Two halves of two vec4 per cell: (density, momentum) and (energy, density * afterglow, 0, 0).
layout(std430, set = 0, binding = 2) buffer StateBuffer { vec4 state[]; };

layout(std430, set = 0, binding = 3) buffer StatsBuffer
{
    uint solidCells;
    uint badCells;          // cells whose update was not finite or not positive, and was repaired
    uint maxTemperature;    // 1/1000 of the stagnation temperature
    uint maxDensity;        // 1/1000 of the free-stream density
    uint silhouette[];      // one bit per column of cells along the flow that meets the craft
} stats;

struct Gas
{
    float rho;
    vec3 u;
    float p;
    float s;                // afterglow: gas that has been through the hot layer, 0 to 1
};

const float RHO_FLOOR = 1e-3;

uint CellIndex(ivec3 c)
{
    return uint((c.z * push.dims.y + c.y) * push.dims.x + c.x);
}

uint StateIndex(uint half_, ivec3 c)
{
    return 2u * (half_ * uint(push.dims.x * push.dims.y * push.dims.z) + CellIndex(c));
}

float FreePressure()
{
    return 1.0 / (push.gamma * push.mach * push.mach);
}

Gas FreeStream()
{
    return Gas(1.0, vec3(0.0, 0.0, 1.0), FreePressure(), 0.0);
}

// p / rho where the free stream is brought to rest.
float StagnationTemperature()
{
    return FreePressure() + 0.5 * (push.gamma - 1.0) / push.gamma;
}

Gas Unpack(vec4 a, vec4 b)
{
    Gas g;
    g.rho = max(a.x, RHO_FLOOR);
    g.u = a.yzw / g.rho;
    g.p = max((push.gamma - 1.0) * (b.x - 0.5 * g.rho * dot(g.u, g.u)), 0.02 * FreePressure() * g.rho);
    g.s = clamp(b.y / g.rho, 0.0, 1.0);
    return g;
}

// Upstream of the box is the free stream; past its other faces the gas leaves as it is.
Gas Load(ivec3 c)
{
    if (c.z < 0)
        return FreeStream();
    c = clamp(c, ivec3(0), push.dims - 1);
    uint i = StateIndex(push.readHalf, c);
    return Unpack(state[i], state[i + 1u]);
}

bool IsSolid(ivec3 c)
{
    if (any(lessThan(c, ivec3(0))) || any(greaterThanEqual(c, push.dims)))
        return false;
    return imageLoad(maskImage, c).x < push.openThreshold;
}

#endif
