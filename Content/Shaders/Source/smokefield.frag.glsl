#version 450
#extension GL_GOOGLE_include_directive : require
// The smoke field's accumulation (docs/battle/smoke.md Z5): a puff's column optical depth here,
// tau = A / (2 pi sigma_l sigma_s) e^(-l^2 / 2 sigma_l^2 - s^2 / 2 sigma_s^2) along and across its stretch (the sim's
// vertical tau), added into its level: rgb its tint times tau, a
// tau. Summing tau is Beer-Lambert's exactly and needs no sorting. Its grain (Z5d): times a noise about 1 fixed in the
// smoke (V4: three layers in turn, each going where the puff has gone since it began), its octaves by the puff's short sigma in metres (no change with
// the zoom), so a small puff gets small billows and a big one big lumps; below the sim's resolution, its mean kept.
#include "Include/smokefield.glsl"

layout(location = 0) in vec2 fragLoc;
layout(location = 1) flat in vec4 fragPuff;
layout(location = 2) in vec4 fragGrain;            // the place in the smoke on the grain's plane, m, in each layer
layout(location = 4) in vec4 fragGone;             // how far it's gone since each layer began, m
layout(location = 6) in vec4 fragThird;           // the third layer's: xy its grain's place, zw how far it's gone
layout(location = 5) flat in vec4 fragFrom;        // log2 of its sigma when each began; how long it's mixed
layout(location = 3) flat in vec4 fragGrainInfo;   // xyz: its three octaves' weights (the gain in them); w: the first's cell, m

layout(location = 0) out vec4 outTau;
layout(location = 1) out vec4 outGone;   // times tau: how far it's gone, over FIELD_GONE
layout(location = 2) out vec4 outFrom;   // times tau: its size when each layer began, how long it's mixed
layout(location = 3) out vec4 outThird;  // times tau: how far it's gone since the third began

layout(set = 3, binding = 0) uniform Layers
{
    vec4 shares;   // xyz: the layers' shares
};

// a lattice point's gradient (one of 8 ways) against x
float grainCorner(ivec2 c, vec2 x)
{
    uint h = uint(c.x) * 0x27d4eb2du ^ uint(c.y) * 0x165667b1u;
    h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12;
    vec2 g = (h & 1u) != 0u ? vec2(0.92388, 0.38268) : vec2(0.38268, 0.92388);
    g *= vec2((h & 2u) != 0u ? 1.0 : -1.0, (h & 4u) != 0u ? 1.0 : -1.0);
    return dot(g, x);
}

// gradient noise in about [-1, 1] on a lattice of cells this wide, wrapped to the grain's period (a power of two of
// cells: a mask); value noise, blended between numbers on the lattice, showed its squares
float grainNoise(vec2 x, float cell)
{
    vec2 q = x / cell, i = floor(q), f = q - i;
    vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    int mask = int(GRAIN_PERIOD / cell + 0.5) - 1;
    ivec2 c0 = ivec2(i) & mask, c1 = (c0 + 1) & mask;
    return 1.5 * mix(mix(grainCorner(c0, f), grainCorner(ivec2(c1.x, c0.y), f - vec2(1, 0)), u.x),
                     mix(grainCorner(ivec2(c0.x, c1.y), f - vec2(0, 1)), grainCorner(c1, f - 1.0), u.x), u.y);
}

float grainAt(vec2 x)
{
    float cell = fragGrainInfo.w;
    return fragGrainInfo.x * grainNoise(x, cell) + fragGrainInfo.y * grainNoise(x, 2.0 * cell) + fragGrainInfo.z * grainNoise(x, 4.0 * cell);
}

void main()
{
    float tau = fragPuff.x * exp(-fragLoc.x * fragLoc.x * fragPuff.y - fragLoc.y * fragLoc.y * fragPuff.w);
    if (fragGrainInfo.x + fragGrainInfo.y + fragGrainInfo.z > 0.0 && tau > 1e-4)
    {
        float n = shares.x * grainAt(fragGrain.xy) + shares.y * grainAt(fragGrain.zw) + shares.z * grainAt(fragThird.xy);
        tau *= max(1.0 + n, 0.0);
    }
    outTau = vec4(fieldTint(fragPuff.z) * tau, tau);
    outGone = fragGone * (tau / FIELD_GONE);
    outFrom = fragFrom * tau;
    outThird = vec4(fragThird.zw * (tau / FIELD_GONE), 0.0, 0.0);
}
