#version 450
#extension GL_GOOGLE_include_directive : require
// The foam lanes (docs/visuals/wakes.md K4, W1): the churned water a ship leaves, taken across the lane as a Gaussian and
// broken into foam. Written in alpha (the most of the lanes crossing; aerated water and surface foam in one number, at the
// end), nothing in rgb: the wake target's slopes are the stamps'.
//  - It's stirred: eddies of the lane's own width and smaller turn the water over as it ages, slower and slower. Where each
//    bit of it was when the ship went by is worked out back along them (closed form, by the water's age alone: nothing kept,
//    nothing that begins again, the same at any clock speed), and its foam read there: so the lane's edges fold and
//    scallop, and its foam is wound and drawn out to threads.
//  - The foam is a net: bright ridges round holes, three sizes. In fresh water the holes are pricks in a white churn; they
//    open as the foam thins, till the threads between are left, and those part.
// Each size fades to its mean as its cells near a pixel, so nothing shimmers zoomed out; the threshold is sharp, its
// softness the net's own change across the pixel (antialiased, not blurred).
// A torpedo's bubble track (docs/visuals/torpedoes.md R2) takes its own branch: the exhaust's bubbles surfacing as a pale
// film of aerated water, patchy along the track, with a sparse fine speckle where they burst (churning while young), not
// the ships' churned white; and, by the slick knob, less of the small waves' slope variance under it (the bubbles'
// outflow smoothing the surface), in the wake target's variance channel.
#include "Include/flow.glsl"

layout(location = 0) in float fragIntensity;
layout(location = 1) in vec2 fragLane;
layout(location = 2) in float fragWidth;
layout(location = 3) in float fragAge;
layout(location = 4) flat in float fragClock;
layout(location = 6) in float fragCentre;   // 0: a lane; else a bow wave's crest's offset across, m
layout(location = 5) flat in vec2 fragKind;   // x: 1 a torpedo's track, else minus the lane's width at the stern, m; y: the slick

layout(location = 0) out vec4 outWake;

float hash(vec2 c)
{
    uvec2 u = uvec2(ivec2(c) & 4095);
    uint n = u.x * 73856093u ^ u.y * 19349663u;
    n = (n ^ (n >> 13)) * 1274126177u;
    return float(n & 0xffffffu) / 16777215.0;
}

float valueNoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

// an octave at p (cells), churning at rate slices a second by how young the water is: two time slices of offsets,
// blended so the contrast holds (weights cos and sin: their squares sum to 1; a plain mix of two unrelated patterns
// halves the variance midway, and through the sharp threshold the foam pulsed at each slice's rhythm); still water
// reads a fixed offset
float octave(vec2 p, float rate, float young, float salt)
{
    float z = fragClock * rate + salt, k = floor(z), u = (z - k) * 1.5707963;
    vec2 o0 = vec2(hash(vec2(k, salt)), hash(vec2(k, salt + 5.0))) * 512.0;
    vec2 o1 = vec2(hash(vec2(k + 1.0, salt)), hash(vec2(k + 1.0, salt + 5.0))) * 512.0;
    float churned = 0.5 + (valueNoise(p + o0) - 0.5) * cos(u) + (valueNoise(p + o1) - 0.5) * sin(u);
    return young > 0.01 ? mix(valueNoise(p + vec2(salt * 37.0, salt * 11.0)), churned, young) : valueNoise(p + vec2(salt * 37.0, salt * 11.0));
}

// a torpedo's track: the film and the speckle in the foam's two layers, the slick as negative variance
vec4 bubbleTrack()
{
    float d = fragLane.y / max(fragWidth, 1e-3);
    float density = clamp(fragIntensity * exp(-d * d), 0.0, 1.5);
    float s = mod(fragLane.x, 81920.0), y = fragLane.y;
    float mpp = max(fwidth(s), fwidth(y));   // before any early out: derivatives need the whole quad
    float young = exp(-fragAge / 20.0);
    if (density < 0.004)
        return vec4(0.0);

    // the film: patches some metres along and across (the gas comes up unevenly), their contrast fading as they near a
    // pixel
    float ap = 1.0 - smoothstep(0.3, 0.8, mpp / 6.0);
    float patchy = valueNoise(vec2(s / 6.0, y / 2.0 + 17.0)) * 0.6 + valueNoise(vec2(s / 2.0, y / 1.0 + 31.0)) * 0.4;
    float film = clamp(density * (1.0 + 0.8 * ap * (patchy - 0.5)), 0.0, 1.0);

    // the speckle: bubbles bursting, 0.6 m and 0.25 m cells, sparse; each octave to its mean as its cells near a pixel,
    // what's lost softening the edge (coverage, not a solid line)
    vec4 cell = vec4(0.6, 0.25, 0.0, 0.0);
    float a1 = 1.0 - smoothstep(0.3, 0.8, mpp / cell.x), a2 = 1.0 - smoothstep(0.3, 0.8, mpp / cell.y);
    float n = 0.5 + 0.6 * a1 * (octave(vec2(s, y) / cell.x, 1.5, young, 4.0) - 0.5) + 0.4 * a2 * (octave(vec2(s, y) / cell.y, 3.0, young, 5.0) - 0.5);
    n = clamp((n - 0.5) * 1.8 + 0.5, 0.0, 1.0);
    float lost = 0.6 * (1.0 - a1) + 0.4 * (1.0 - a2);
    float t = 1.0 - 0.45 * density * (0.6 + 0.4 * young), soft = max(max(fwidth(n), 0.03), 0.5 * lost);
    float speck = smoothstep(t - soft, t + soft, n) * clamp(density, 0.0, 1.0) * (1.0 - 0.6 * lost);

    // packed as the lanes' two layers: the film in 0-0.4, a speck taking its pixel up to surface foam (a burst is
    // aerated water too); the slick: less of the small waves' variance (the sea's shading keeps a floor), as much as the
    // film is there
    return vec4(0.0, 0.0, -fragKind.y * film, mix(0.4 * film, 0.82, speck));
}

// how far the water's own eddies have turned by an age, s: they die down as they go
float churnClock(float age)
{
    return 5.0 * log(1.0 + age / 5.0);
}

// where the water at q, m along and across the lane, was when it was left there, age s ago, in a lane w m wide: back
// through eddies of about its width, then smaller ones, two short steps each. An eddy's own turning dies as the time
// since (a wake's turbulence): log of the age, the small ones sooner spent. Its curl stirs and piles nothing up
vec2 stirredFrom(vec2 q, float w, float w0, float age, float mpp)
{
    // wider in some stretches, narrower in others
    float size = log2(max(w, 2.0)) + 0.6 + 0.9 * flowNoise(vec2(q.x / (16.0 * w0 + 30.0), 7.0), 0.0).x, top = floor(size + 1.0), turned = log(1.0 + age / 4.0);
    for (int i = 0; i < 4; i++)
    {
        float oct = top - float(i), off = oct - size + 0.6;
        float cell = exp2(oct), far = exp(-0.7 * off * off) * smoothstep(1.0, 3.0, cell / mpp);
        far *= smoothstep(1.6, 0.8, off) * smoothstep(-2.4, -1.5, off);   // none where a size comes in or drops out (seams)
        if (far < 0.02)
            continue;
        float cs = cos(1.7 * oct), sn = sin(1.7 * oct);
        mat2 r = mat2(cs, sn, -sn, cs);
        float reach = 0.5 * far * cell * 0.04 * min(turned, 2.4 - 0.8 * off);
        for (int k = 0; k < 2; k++)
        {
            vec2 slope = flowNoise(r * q / cell + 31.7 * oct, 0.04 * turned).yz * r;
            q += reach * vec2(slope.y, -slope.x);
        }
    }
    return q;
}

void main()
{
    if (fragKind.x > 0.5)
    {
        outWake = bubbleTrack();
        return;
    }
    float w = max(fragWidth, 1.0), age = max(fragAge, 0.0);
    // the lane in metres, along wrapped so the floats stay small
    vec2 q = vec2(mod(fragLane.x, 81920.0), fragLane.y);
    float mpp = max(length(fwidth(q)), 1e-3) * 0.7;   // metres a pixel (before anything that may return: derivatives need the whole quad)
    // what's fixed to the water is sized by the lane at the stern, w0, never by its width now: that grows, and the pattern,
    // kilometres from where its measure starts, would slide along
    float w0 = max(-fragKind.x, 1.0);
    vec2 q0 = stirredFrom(q, w, w0, age, mpp);

    // how much foam: across the lane where the water came from, a little more left at its edges as it ages (the middle
    // clears first), and faded out inside the ribbon's own edge
    float d = (q0.y - fragCentre) / w, aged = 1.0 - exp(-age / 60.0);
    float across = exp(-d * d) * (1.0 + 0.7 * aged * d * d) * (1.0 - smoothstep(1.9, 2.4, abs(fragLane.y - fragCentre) / w));
    if (abs(fragCentre) > 1e-3)
    {
        // a bow wave's crest (HullFoam): sharp on its outside, and inward the foam it has left lying, thinner the older
        float in01 = -d * sign(fragCentre);
        across = (in01 > 0.0 ? exp(-in01) : exp(-25.0 * in01 * in01)) * (1.0 - smoothstep(3.0, 3.9, in01));
    }
    float density = clamp(fragIntensity * across, 0.0, 1.5);

    // the net, on the water as it was; drawn out along the lane (the wash streams aft). The small cells go only part of the way
    // back: bubbles join up again as they're drawn apart, or all of it would be combed out to hairs
    vec2 along = vec2(0.6, 1.0), p1 = mix(q, q0, 0.7) * along, p2 = mix(q, q0, 0.45) * along, p3 = mix(q, q0, 0.3) * along;
    vec3 cell = vec3(0.5 * w0 + 2.0, 2.4, 0.9), full = vec3(0.45, 0.33, 0.22);
    // what a pixel covers of each: more where the stirring has drawn it thin, so threads finer than a pixel go too
    vec3 foot = 0.7 * vec3(length(fwidth(p1)), length(fwidth(p2)), length(fwidth(p3)));
    vec3 amp = full * (1.0 - smoothstep(vec3(0.10), vec3(0.36), foot / cell));
    float n1 = amp.x > 0.0 ? abs(flowNoise(p1 / cell.x, 0.02 * churnClock(age)).x) : 0.35;
    float n2 = amp.y > 0.0 ? abs(flowNoise(p2 / cell.y + 17.0, 0.06 * churnClock(age)).x) : 0.35;
    float n3 = amp.z > 0.0 ? abs(flowNoise(p3 / cell.z + 41.0, 0.12 * churnClock(age)).x) : 0.35;
    // 1 on the ridges, 0 in the middle of the holes, about 0.5 on the whole
    float net = clamp(0.5 + 1.8 * (amp.x * (0.35 - n1) + amp.y * (0.35 - n2) + amp.z * (0.35 - n3)), 0.0, 1.0);
    float lost = dot(full - amp, vec3(0.32));

    // clumps: some stretches foamier, some thin
    float clump = 1.0 + 0.5 * (0.3 + 0.7 * aged) * flowNoise(q0 / vec2(6.0 * w0 + 12.0, 2.0 * w0 + 4.0) + 71.0, 0.0).x;
    float foamy = density * clump, fresh = exp(-age / 14.0);
    float heap = fresh > 0.02 ? flowNoise(q0 / vec2(2.2 * w0, 0.8 * w0) + 113.0, 0.05 * churnClock(age)).x : 0.0;   // the screws' boils: heaps of white, darker water welling between
    float t = 1.0 - 0.95 * clamp(foamy, 0.0, 1.0) - 0.35 * fresh * density * (1.0 + 1.6 * heap), soft = max(max(fwidth(net), 0.03), 1.3 * lost);
    float cover = smoothstep(t - soft, t + soft, net);
    // thickest on the ridges and in the churn; round them a film, thin enough to see the water through
    float thick = mix(0.55 + 0.45 * clamp((net - t) / 0.5, 0.0, 1.0), 0.82 + 0.5 * (amp.y * (0.35 - n2) + 2.0 * amp.z * (0.35 - n3)), fresh), film = 0.3 * smoothstep(t - 0.45, t, net);
    float white = max(cover * thick, film) * clamp(2.2 * foamy, 0.0, 1.0);

    // two layers in the one channel (the user, 2026-10-15: solid white read as snow, not churning water): the aerated
    // water under the lane, soft, cloudy with the big eddies, in 0-0.4; the surface foam over it in the rest. seaShade lightens the
    // water by the first and lays translucent white by the second
    float aerated = clamp(density, 0.0, 1.0) * (0.85 + 0.6 * amp.x / full.x * (0.35 - n1)) * mix(1.0, clump, 0.5);
    outWake = vec4(0.0, 0.0, 0.0, 0.4 * clamp(aerated, 0.0, 1.0) + 0.6 * white);
}
