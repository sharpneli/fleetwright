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

// one corner's share: its value and slope at x from it, its gradient turned by turn, either way
vec3 flowCorner(ivec2 c, vec2 x, float turn)
{
    float t = 0.5 - dot(x, x);
    if (t <= 0.0)
        return vec3(0.0);
    uvec2 h = flowHash(c);
    float a = float(h.x >> 8) * (FlowTurn / 16777216.0) + ((h.y & 256u) != 0u ? turn : -turn);
    vec2 g = vec2(cos(a), sin(a));
    float t2 = t * t, t4 = t2 * t2, gx = dot(g, x);
    return vec3(t4 * gx, t4 * g - 8.0 * t2 * t * gx * x);
}

// the noise about [-1, 1] at p (features about 1 across), yz its slope; turn: radians its gradients have turned
vec3 flowNoise(vec2 p, float turn)
{
    const float F = 0.36602540, G = 0.21132487;
    vec2 i = floor(p + (p.x + p.y) * F), x0 = p - i + (i.x + i.y) * G;
    ivec2 c = ivec2(i), o = x0.x > x0.y ? ivec2(1, 0) : ivec2(0, 1);
    return 99.2 * (flowCorner(c, x0, turn) + flowCorner(c + o, x0 - vec2(o) + G, turn) + flowCorner(c + 1, x0 - 1.0 + 2.0 * G, turn));
}

// an octave of cells 2^oct m: how many times faster than the clock it turns (small eddies faster, about as their size to
// the -2/3; whole numbers, so the clock can wrap at a full turn)
float flowRate(float oct)
{
    return max(floor(exp2((6.0 - oct) * 0.6667) + 0.5), 1.0);
}

// one octave at q, m, where the coarser ones' push has carried it; adds its own push (its curl, m), and to n its
// value (x) and how high it stands (y, m: as its size, so small eddies are low)
void flowOctave(vec2 q, float oct, float clock, float weight, float curl, inout vec2 push, inout vec2 n)
{
    float cell = exp2(oct), cs = cos(1.7 * oct), sn = sin(1.7 * oct);
    mat2 r = mat2(cs, sn, -sn, cs);   // each octave its own way round and place, so their lattices never line up
    vec3 f = flowNoise(r * (q + push) / cell + 31.7 * oct, clock * flowRate(oct));
    vec2 slope = f.yz * r;            // turned back (r transposed)
    push += weight * curl * cell * vec2(slope.y, -slope.x);
    n += f.x * vec2(weight, 0.16 * cell * min(2.0 * weight, 1.0));
}
