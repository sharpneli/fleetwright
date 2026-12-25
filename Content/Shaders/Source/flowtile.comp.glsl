#version 450
#extension GL_GOOGLE_include_directive : require
// One layer of the smoke's noise worked out for a frame (Include/flow.glsl's flowNoise, FlowTile.cs): the value and its slope over
// FLOW_CELLS of its lattice's cells a side, laid out along the lattice's own skewed axes, where it repeats exactly. Every
// pixel of every puff reads it from here instead of working the same noise out again.
#define FLOW_BAKE
#include "Include/flow.glsl"

layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 1, binding = 0, rgba16f) uniform writeonly image2D tile;
layout(set = 2, binding = 0) uniform Params
{
    vec4 info;   // x: the layer's turn, radians
};

void main()
{
    ivec2 at = ivec2(gl_GlobalInvocationID.xy);
    vec2 s = (vec2(at) + 0.5) * float(FLOW_CELLS) / vec2(imageSize(tile));
    const float G = 0.21132487;
    imageStore(tile, at, vec4(flowNoise(s - (s.x + s.y) * G, info.x), 0.0));   // unskewed: the place it is
}
