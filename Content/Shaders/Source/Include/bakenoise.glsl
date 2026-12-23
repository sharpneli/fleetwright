// Value noise for the sprite bake (shipbake.frag): repeatable, in ship metres.
float hash21(vec2 p)
{
    uvec2 q = uvec2(ivec2(floor(p))) * uvec2(1597334677u, 3812015801u);
    uint n = (q.x ^ q.y) * 1597334677u;
    n ^= n >> 15;
    n *= 2246822519u;
    n ^= n >> 13;
    return float(n >> 8) / 16777215.0;
}

float vnoise(vec2 p)
{
    vec2 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1, 0)), f.x), mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), f.x), f.y);
}

// four octaves, 0 to 1, 0.5 in the mean
float fbm(vec2 p)
{
    float s = 0.0, a = 0.5;
    for (int i = 0; i < 4; i++)
    {
        s += a * vnoise(p);
        p = p * 2.03 + 19.1;
        a *= 0.55;
    }
    return s / 1.0092;
}
