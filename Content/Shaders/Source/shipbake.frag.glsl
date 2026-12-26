#version 450
#extension GL_GOOGLE_include_directive : require
// Shipgen bake (docs/visuals/sprite-rework.md R2): one draw of a part, all its layers at once, at several samples a pixel
// (shipresolve.frag averages them down). Its colour with its finish (planks, plates, linoleum: worked out here in ship
// metres, the mean of each the colour as given); its material; where wear shows on it (dirt and rust, for the ship
// shaders to scale by a ship's own wear); its heights, by the draw's profile (Lower's ReliefPx) less the chamfer round
// its outline.
layout(location = 0) in vec2 fragPx;

struct Edge { vec4 ab; };
layout(std430, set = 2, binding = 0) readonly buffer Edges { Edge edges[]; };   // outlines, canvas px

layout(set = 3, binding = 0) uniform Paint
{
    vec4 colour;    // sRGB-coded, not premultiplied
    vec4 p0, p1;    // the relief profile's parameters
    vec4 relief;    // x: the profile's kind (0: paint); y: the chamfer's width, px; z: its drop, m; w: its first edge
    vec4 material;  // x: roughness, y: metallic, z: the finish, w: the outline's edges
    vec4 frame;     // xy: canvas px 0 in ship metres; z: metres a px; w: the ship's seed
    vec4 worn;      // the era's grime, soot, rust and wood wear
    vec4 strips;    // the outline's edges filed by strips along x: their left, px; how many a px; how many (0: not filed)
};

layout(location = 0) out vec4 outColour;     // premultiplied, sRGB-coded
layout(location = 1) out vec4 outMaterial;   // roughness, metallic, -, by its alpha
layout(location = 2) out vec4 outWear;       // dirt (wearDirt's coding), rust, -, by its alpha
layout(location = 3) out vec2 outHeight;     // x: the surface, m; y: the same (what hangs clear doesn't write it)

#include "Include/bakenoise.glsl"
#include "Include/shipwear.glsl"

vec3 toLinear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
vec3 toSrgb(vec3 c) { c = clamp(c, 0.0, 1.0); return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }

float edgeM = 1e9;   // how far the chamfered outline is, metres (as far as the chamfer looks)

float height()
{
    int kind = int(relief.x + 0.5);
    vec2 d = fragPx - p0.xy;
    float h = p0.z;
    if (kind == 2)        // cylinder: across the axis, in radii
    {
        float t = dot(d, p1.xy);
        h += p0.w * sqrt(max(1.0 - t * t, 0.0));
    }
    else if (kind == 3)   // dome: the offset into the unit disc
    {
        vec2 q = vec2(dot(p1.xy, d), dot(p1.zw, d));
        h += p0.w * sqrt(max(1.0 - dot(q, q), 0.0));
    }
    else if (kind == 4)   // slope
        h += dot(d, p1.xy);
    if (relief.y > 0.0)   // the chamfer: down toward the nearest edge
    {
        float best = relief.y * relief.y;
        int first = int(relief.w + 0.5), n = int(material.w + 0.5);
        if (strips.z > 0.0)   // a long outline: only those as near as the chamfer is wide
        {
            vec4 strip = edges[first + clamp(int((fragPx.x - strips.x) * strips.y), 0, int(strips.z) - 1)].ab;
            first = int(strip.x + 0.5);
            n = int(strip.y + 0.5);
        }
        for (int i = first; i < first + n; i++)
        {
            vec4 e = edges[i].ab;
            vec2 a = fragPx - e.xy, b = e.zw - e.xy;
            vec2 q = a - b * clamp(dot(a, b) / max(dot(b, b), 1e-9), 0.0, 1.0);
            best = min(best, dot(q, q));
        }
        h -= relief.z * (1.0 - sqrt(best) / relief.y);
        edgeM = sqrt(best) * frame.z;
    }
    return h;
}

// planks along the ship, 26 cm by 7 m, each its own tone, caulked seams and butts
float planks(vec2 p)
{
    const float W = 0.26, L = 7.0;
    float row = floor(p.y / W), u = p.x + hash21(vec2(row, 3.0)) * L, k = floor(u / L);
    float t = 0.84 + 0.30 * hash21(vec2(row, k));
    t *= p.y - row * W < 0.15 * W ? 0.60 : 1.0;
    t *= u - k * L < 0.06 ? 0.65 : 1.0;
    t *= 1.0 + 0.22 * (vnoise(vec2(p.x * 0.7, p.y * 9.0)) - 0.5);
    return t / (0.99 * 0.94 * (1.0 - 0.35 * 0.06 / L));
}

// steel plates l by w, their seams dark
float plates(vec2 p, float l, float w, float vary)
{
    float row = floor(p.y / w), u = p.x + mod(row, 2.0) * 0.5 * l, k = floor(u / l);
    float t = 1.0 + vary * (hash21(vec2(row, k) + 7.0) - 0.5) * 2.0;
    bool seam = p.y - row * w < 0.045 || u - k * l < 0.045;
    return (seam ? t * 0.72 : t) / (1.0 - 0.28 * (0.045 / w + 0.045 / l));
}

void main()
{
    vec2 p = frame.xy + fragPx * frame.z, ps = p + frame.w * vec2(37.3, 91.7);
    int finish = int(material.z + 0.5);
    float a = colour.a;
    outHeight = vec2(relief.x > 0.5 ? height() : 0.0);
    if (finish >= 20)   // marks of wear alone: nothing of the colour or the material
    {
        outColour = outMaterial = vec4(0.0);
        if (finish == 20)   // soot from a funnel at p0.xy (ship metres), p0.z long, p0.w wide, blown aft
        {
            float u = (p0.x - p.x) / p0.z, v = (p.y - p0.y) / p0.w / (0.45 + clamp(u, 0.0, 2.0));
            float m = u < -0.25 ? 0.0 : exp(-abs(u) * 1.9 - v * v * 1.8) * smoothstep(-0.25, 0.0, u);
            m *= worn.y * (0.7 + 1.1 * fbm(ps / 3.0));
            float k = clamp(m, 0.0, 1.0);
            outWear = vec4(wearDirt(0.55) * k, 0.0, 0.0, k);
        }
        else   // rust that breaks out at wear p0.x
            outWear = vec4(wearDirt(0.0), wearRust(p0.x + 0.5 * (1.0 - worn.z)), 0.0, 1.0) * a;
        return;
    }
    vec3 rgb = toLinear(colour.rgb);
    vec2 mat = material.xy;
    // dirt: a broad unevenness, a grain, and patches with an edge to them, drawn out along the planks on wood
    bool laid = finish == 1 || finish == 3;
    vec2 pd = laid ? vec2(ps.x / 3.2, ps.y / 0.8) : ps / 1.7;
    float patches = smoothstep(0.54, 0.70, fbm(pd + 17.0) * 0.72 + fbm(ps / 7.0 + 3.0) * 0.28);
    float dirt = worn.x * (-0.03 - 0.26 * (fbm(ps / 7.0) - 0.5) - 0.30 * (fbm(ps / 0.45) - 0.5) + 0.21 * patches);
    // rust on steel: along the edges, where the paint goes first, and in spots
    float rust = 0.0;
    if (!laid && material.y < 0.5)
    {
        float spot = fbm(ps / 0.35 + 41.0) * 0.6 + fbm(ps / 2.6 + 23.0) * 0.4;
        float edge = edgeM < 1e8 ? 1.0 - smoothstep(0.0, 0.16, edgeM) : 0.0;
        rust = wearRust(1.28 - 2.6 * max(spot - 0.52, 0.0) - 0.42 * edge * smoothstep(0.40, 0.62, spot) + 0.35 * (1.0 - worn.z));
    }
    if (finish == 1)
    {
        rgb *= planks(p);
        dirt -= worn.w * 0.5 * max(fbm(vec2(ps.x / 14.0, ps.y / 5.0) + 5.0) - 0.52, 0.0);   // bleached by sun and salt
    }
    else if (finish == 2)
        rgb *= plates(p, 6.0, 1.6, 0.07);
    else if (finish == 3)   // linoleum in strips across the deck, brass edging
    {
        const float Strip = 1.8, Edging = 0.08, Mix = 0.75;
        const vec3 brass = vec3(0.50, 0.34, 0.11);
        float q = p.x / Strip, k = floor(q), s = Mix * Edging / Strip;
        rgb = max((rgb - s * brass) / (1.0 - s), 0.0);   // the mean with its edging the colour as given
        rgb *= 0.90 + 0.20 * hash21(vec2(k, 11.0));
        if ((q - k) * Strip < Edging)
        {
            rgb = mix(rgb, brass, Mix);
            mat = vec2(0.4, 0.7);
        }
    }
    else if (finish == 4)   // the lighter plating of roofs and houses
        rgb *= plates(p, 3.6, 1.7, 0.045);
    outColour = vec4(toSrgb(rgb) * a, a);
    outMaterial = vec4(mat * a, 0.0, a);
    outWear = vec4(wearDirt(dirt), rust, 0.0, 1.0) * a;
}
