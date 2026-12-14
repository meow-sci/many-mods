#ifndef SKY_FAWKES_GLOW_GLSL
#define SKY_FAWKES_GLOW_GLSL

// Sky Fawkes - what the drawing stages share: one craft's parameters for one view, and the noise its gas is drawn with.
// Everything is in the cells of the craft's box, +z downstream.

// Sync with CraftDraw in src/Rendering/GasPush.cs (tools/check_shaders.py compares them).
struct CraftDraw
{
    mat4 cellToClip;
    vec4 camera;        // xyz the camera in cells, w the animation phase (body radii of travel)
    vec4 layer;         // rgb shock-layer radiance a cell of depth, w the view mode (0 plasma, 1 and 2 slices)
    vec4 wake;          // rgb wake radiance a cell of depth, w length of the trail in cells
    vec4 hull;          // rgb glow of the hull at its hottest, w 1 when the camera sits inside the craft
    vec4 size;          // xy cells across and along the box, z body radius in cells, w cell station of the craft's back
    vec4 streak;        // x contrast 0..1, y seed, z step length in cells, w most steps a ray
    vec4 trail;         // x raggedness toward the end, y pixels of the view a cell covers at clip w = 1, zw share of the scene hidden a cell of layer and of trail
    vec4 cellFromAsmbX; // rows of assembly axes (m) -> cells
    vec4 cellFromAsmbY;
    vec4 cellFromAsmbZ;
    vec4 streamer;      // x longest in cells, y half-width at the root in cells, z brightness, w how much it hides of the scene
    vec4 ribbon;        // x how much a streamer narrows on its way back: 0 not at all, 1 evenly; y how unlike one another they are, 0 for even ones; z thickness of the craft across the flow over its body radius, 1 for a round one; w brightness of the plume they spread out into
    vec4 spark;         // x shedding rate, y brightness, z length, w width
    vec4 hot;           // rgb radiance of gas and sparks fresh off the hull, w how much brighter the craft is drawn for being far away
    vec4 cool;          // rgb radiance they cool to, w half-width in pixels of the glare round a craft far away, 0 for none
    vec4 copies;        // how much of the glow is read from the field at half its cells across (x) and at a quarter (y), 0..1;
                        // z 1 when the strands close by the camera are spread out and layer 3 is drawn
};

layout(push_constant) uniform DrawPush
{
    uint craft;         // index into crafts
    uint layer;         // of the streamers: 0 all, 1 the plume only, at half the view's resolution, 2 the strands only, 3 as 1 those spread out beside the camera; LAYER_QUARTER and LAYER_UP below
    vec2 pixel;         // one pixel of the target over its size
} push;

layout(set = 0, binding = 0) uniform sampler2D sceneDepth;
layout(set = 0, binding = 1) uniform sampler3D noiseBlock;
layout(set = 0, binding = 2) uniform sampler2D halfGlow;
layout(std430, set = 0, binding = 3) readonly buffer CraftBuffer { CraftDraw crafts[]; };

// Share of the trail's glow left at a distance behind the craft's back, 0 there to 1 at the end of the trail.
float TrailFade(float x)
{
    x = clamp(x, 0.0, 1.0);
    float end = 1.0 - x;
    return exp(-2.6 * x) * end * sqrt(end);
}

// Gas that has cooled on its way back is redder.
vec3 Cooled(vec3 color, float x)
{
    return color * mix(vec3(1.0), vec3(1.0, 0.45, 0.2), smoothstep(-0.2, 0.4, x));
}

// How far the camera is ahead of a craft: 1 within 23 degrees of the flow as seen from the craft, 0 from 46 on. From
// there the heat shield's face is seen against the gas that leaves its edge, and both are drawn for that (Glow.frag,
// Streamer.frag). `size` and `camera` as in CraftDraw.
float CameraAhead(vec4 size, vec4 camera)
{
    const vec2 AHEAD = vec2(0.7, 0.92);
    return smoothstep(AHEAD.x, AHEAD.y, normalize(vec3(vec2(0.5 * size.x), 0.5 * size.w) - camera.xyz).z);
}

// A craft far away is drawn brighter, or it would be lost among the stars (FarLook): its faint parts by the whole of the
// boost, its bright ones hardly. So the glow keeps its hue and its contrast, and its head does not grow into a white disc.
vec3 Lifted(vec3 glow, float boost)
{
    const float KNEE = 0.5;
    float peak = max(glow.r, max(glow.g, glow.b));
    return glow * (1.0 + (max(boost, 1.0) - 1.0) * KNEE / (KNEE + peak));
}

// Added to a layer that is drawn at a quarter of the view's resolution, and in the join's layer when it lays that target
// over the half-resolution one. Sync with PlasmaRenderer.Draw.cs.
const uint LAYER_QUARTER = 4u, LAYER_UP = 8u;

// The pixel of the view whose depth stands for one of the half-resolution target, and for one of the quarter-resolution
// target: not always the same one of the four or sixteen, so that at an outline both sides are drawn.
ivec2 ViewOfHalf(ivec2 pixel)
{
    return min(pixel * 2 + ivec2((pixel.x ^ pixel.y) & 1), textureSize(sceneDepth, 0) - 1);
}

ivec2 ViewOfQuarter(ivec2 pixel)
{
    return min(pixel * 4 + 1 + ivec2((pixel.x ^ pixel.y) & 1), textureSize(sceneDepth, 0) - 1);
}

// How much longer a craft is across the flow than it is thick: 0 for a round one (0.89 by this measure), 1 for a
// booster side-on.
float Longer(CraftDraw c) { return 1.0 - smoothstep(0.74, 0.87, c.ribbon.z); }

// Over how many body radii a strand draws together out of the plume: its own distance, less for a short one. Up to there
// the streamers are one flame.
float Forming(CraftDraw c, float other, float reach)
{
    const vec2 FORMING = vec2(2.0, 6.0);
    return min(c.ribbon.z * mix(FORMING.x, FORMING.y, other), 0.6 * reach);
}

float Random(uint n)
{
    n ^= n >> 16;
    n *= 0x7feb352du;
    n ^= n >> 15;
    n *= 0x846ca68bu;
    n ^= n >> 16;
    return float(n >> 8) / 16777216.0;
}

#endif
