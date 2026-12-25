// Flow noise (docs/visuals/hits-and-fires.md V3; after Perlin and Neyret 2001): what stirs the smoke's drawing. Simplex
// noise whose gradients turn in place, some one way and some the other, so its eddies roll over instead of sliding or
// boiling; and each octave carried by the curl of those above it (a curl has no divergence: it stirs, and makes or loses
// nothing). Closed form in the place and the clock: nothing is kept between frames, so nothing smears, swims or flickers.

const float FlowTurn = 6.2831853;

uvec2 flowHash(ivec2 c)
{
    uvec2 h = uvec2(c) * uvec2(0x9E3779B1u, 0x85EBCA77u);
    h.x ^= h.y >> 15; h.y ^= h.x >> 13;
    h.x = (h.x ^ h.y) * 0xC2B2AE3Du; h.x ^= h.x >> 16;
    h.y = (h.y + h.x) * 0x27D4EB2Fu; h.y ^= h.y >> 15;
    return h;
}

// The tile (V11, FlowTile.cs, flowtile.comp): this noise for the frame, a layer a size of eddy, over FLOW_CELLS of the lattice's
// cells a side (its corners wrap there). Define FLOW_TILE as its binding before the include for flowStir, which reads it.
#define FLOW_CELLS 32
#define FLOW_LAYERS 11
#define FLOW_TOP 8

// one corner's share: its value and slope at x from it, its gradient turned either way, by 2 to 6 quarters of turn: each at
// its own rate (all at one, every eddy of a size swelled and sank in step), whole so the clock can wrap
vec3 flowCorner(ivec2 c, vec2 x, float turn)
{
    float t = 0.5 - dot(x, x);
    if (t <= 0.0)
        return vec3(0.0);
#ifdef FLOW_BAKE
    c &= FLOW_CELLS - 1;
#endif
    uvec2 h = flowHash(c);
    float a = float(h.x >> 8) * (FlowTurn / 16777216.0) + ((h.y & 256u) != 0u ? turn : -turn) * float(2u + (h.y >> 9) % 5u);
    vec2 g = vec2(cos(a), sin(a));
    float t2 = t * t, t4 = t2 * t2, gx = dot(g, x);
    return vec3(t4 * gx, t4 * g - 8.0 * t2 * t * gx * x);
}

// the noise about [-1, 1] at p (features about 1 across), yz its slope; turn: radians a quarter of its gradients' mean turning
vec3 flowNoise(vec2 p, float turn)
{
    const float F = 0.36602540, G = 0.21132487;
    vec2 i = floor(p + (p.x + p.y) * F), x0 = p - i + (i.x + i.y) * G;
    ivec2 c = ivec2(i), o = x0.x > x0.y ? ivec2(1, 0) : ivec2(0, 1);
    return 99.2 * (flowCorner(c, x0, turn) + flowCorner(c + o, x0 - vec2(o) + G, turn) + flowCorner(c + 1, x0 - 1.0 + 2.0 * G, turn));
}

#ifdef FLOW_TILE
layout(set = 2, binding = FLOW_TILE) uniform sampler2DArray flowTile;

// flowNoise at p for the eddies of 2^oct m, from the tile: turned to the frame's clock, small ones faster, about as their size to
// the -2/3 (FlowTile.Rate; whole numbers, so the clock can wrap at a full turn; 256 m and up once)
vec3 flowRead(vec2 p, float oct)
{
    const float F = 0.36602540;
    return textureLod(flowTile, vec3((p + (p.x + p.y) * F) / float(FLOW_CELLS), clamp(float(FLOW_TOP) - oct, 0.0, float(FLOW_LAYERS - 1))), 0.0).xyz;
}

// what stirring gives at a place
struct Stir
{
    vec2 push;    // where the curl carried the smoke here from, m
    float value;  // the billows, about 0
    vec2 slope;   // their height's slope (m a metre; an eddy stands as its size, so small ones are low)
};

// the smoke's stirring at q, m, a place in the smoke itself (V4: it goes where the smoke goes): eddies from about its own
// size (2^size m) down four octaves, larger in some patches and smaller in others. Mild and soon gone toward the small ones
// (V5): from above one looks through the whole depth of it, and what's small averages out. old: 0 fresh to 1 long mixed, when
// it's fainter still; puffy: how far its billows are rounded heaps with creases between (thick and fresh) and not plain
// mottling; mpp: metres a pixel there (an octave goes before it's a few pixels)
Stir flowStir(vec2 q, float size, float old, float puffy, float mpp, float curl)
{
    Stir st = Stir(vec2(0.0), 0.0, vec2(0.0));
    float c = max(size + 0.9 * flowRead(q / 410.0, 8.0).x + 0.6 * flowRead(q / 97.0 + 7.3, 8.0).x, 1.0);
    float top = floor(c + 1.5), fall = mix(0.55, 0.38, old), gain = 0.42 * mix(1.0, 0.45, old);
    for (int i = 0; i < 5; i++)
    {
        float oct = top - float(i), under = c - oct;
        float w = under < 0.0 ? exp(-1.2 * under * under) : pow(fall, under);
        w *= gain * smoothstep(-1.5, -0.6, under) * smoothstep(3.5, 2.6, under) * smoothstep(2.0, 6.0, exp2(oct) / mpp);
        if (w < 0.002)
            continue;
        // each octave its own way round and place, so their lattices never line up, carried by the push of those above it
        float cell = exp2(oct), cs = cos(1.7 * oct), sn = sin(1.7 * oct);
        mat2 r = mat2(cs, sn, -sn, cs);
        vec3 f = flowRead(r * (q + st.push) / cell + 31.7 * oct, oct);
        vec2 slope = f.yz * r;            // turned back (r transposed)
        st.push += w * curl * cell * vec2(slope.y, -slope.x);
        float high = sqrt(f.x * f.x + 0.012);   // heaps: high where the noise crosses nothing, creased where it's strong
        st.value += w * mix(f.x, 1.7 * (0.34 - high), puffy);
        st.slope += 0.32 * w * slope * mix(1.0, -1.7 * f.x / high, puffy);
    }
    return st;
}

// the layers' sum: st with x's share w added (the shares' squares add to 1, whatever the time: SmokeLayers)
void flowAdd(inout Stir st, Stir x, float w)
{
    st.push += w * x.push;
    st.value += w * x.value;
    st.slope += w * x.slope;
}
#endif
