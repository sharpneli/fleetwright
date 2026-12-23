#version 450
#extension GL_GOOGLE_include_directive : require
// The sprite bake's second half (docs/visuals/sprite-rework.md R2): the layers shipbake.frag drew at S x S samples a pixel,
// averaged down to the sprite's textures. The colour averages in linear light by coverage; the normal is each sample's
// own, from the heights round it, averaged and not renormalised (its length is the roughness's input: Toksvig, in
// shiplight.glsl), so a chamfer or a rail thinner than a pixel still tilts it; ambient occlusion looks round from every
// sample; the height map takes the tallest solid and, apart, what hangs clear of it (a yard, a mast's top), which shuts
// no light from what is under it here: the shadows' march does that. Hollows gather dirt here, where they are known.
layout(set = 2, binding = 0) uniform sampler2D colourTex;
layout(set = 2, binding = 1) uniform sampler2D materialTex;
layout(set = 2, binding = 2) uniform sampler2D wearTex;
layout(set = 2, binding = 3) uniform sampler2D heightTex;

layout(set = 3, binding = 0) uniform Params
{
    vec4 at;      // xy: the output's pixel (0, 0) in the drawn tile, samples; z: samples a pixel; w: samples a metre
    vec4 params;  // x: the steepest slope a normal shows; y: how dark AO goes; z: a metre in the height map's red; w: the
                  // era's grime
};

layout(location = 0) out vec4 outColour;     // sRGB-coded, not premultiplied
layout(location = 1) out vec4 outNormal;     // biased xyz, AO
layout(location = 2) out vec4 outMaterial;   // roughness, metallic, dirt, rust, not premultiplied
layout(location = 3) out vec2 outHeight;     // the tallest solid; what hangs clear over it, 0 for nothing

#include "Include/shipwear.glsl"

vec3 toLinear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
vec3 toSrgb(vec3 c) { return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }

ivec2 size;
bool hung = false;   // the sample is of something that hangs: it sees the surfaces, what's under them only the solids
float H(ivec2 q) { vec2 h = texelFetch(heightTex, clamp(q, ivec2(0), size - 1), 0).rg; return hung ? h.r : h.g; }

const float Reach[6] = float[](0.2, 0.45, 0.9, 1.6, 2.6, 4.0);   // how far AO looks, metres

void main()
{
    size = textureSize(heightTex, 0);
    int S = int(at.z + 0.5);
    ivec2 o = ivec2(at.xy + 0.5) + ivec2(gl_FragCoord.xy) * S;
    vec3 rgb = vec3(0.0), n = vec3(0.0);
    vec2 mat = vec2(0.0), wear = vec2(0.0);
    float cover = 0.0, open = 0.0, top = 0.0, hang = 0.0;
    int dir = 0, hangs = 0;
    for (int j = 0; j < S; j++)
        for (int i = 0; i < S; i++, dir++)
        {
            ivec2 q = o + ivec2(i, j);
            vec4 c = texelFetch(colourTex, q, 0);
            vec2 h = texelFetch(heightTex, q, 0).rg;
            top = max(top, h.g);
            hung = h.r > h.g + 0.01;
            if (hung)
            {
                hang = max(hang, h.r);
                hangs++;
            }
            if (c.a <= 0.0)
                continue;
            rgb += toLinear(c.rgb / c.a) * c.a;
            cover += c.a;
            vec4 m = texelFetch(materialTex, q, 0), w = texelFetch(wearTex, q, 0);
            mat += m.rg;
            wear += w.a > 0.0 ? w.rg / w.a * c.a : vec2(wearDirt(0.0), 0.0) * c.a;
            // Sobel, clamped: a wall is a rim, not a black line
            float a = H(q + ivec2(-1, -1)), b = H(q + ivec2(0, -1)), d = H(q + ivec2(1, -1)), e = H(q + ivec2(-1, 0)), f = H(q + ivec2(1, 0)),
                  g = H(q + ivec2(-1, 1)), k = H(q + ivec2(0, 1)), l = H(q + ivec2(1, 1));
            vec2 s = vec2(d + 2.0 * f + l - a - 2.0 * e - g, g + 2.0 * k + l - a - 2.0 * b - d) * at.w / 8.0;
            float sl = length(s);
            if (sl > params.x)
                s *= params.x / sl;
            n += vec3(-s, 1.0) / sqrt(dot(s, s) + 1.0) * c.a;
            // the horizon in four directions, turned from sample to sample
            float shut = 0.0;
            for (int r = 0; r < 4; r++)
            {
                float t = (float(r) + float(dir) / float(S * S)) * 1.5707963;
                vec2 u = vec2(cos(t), sin(t));
                float best = 0.0;
                for (int z = 0; z < 6; z++)
                    best = max(best, (H(q + ivec2(round(u * Reach[z] * at.w))) - h.r) / Reach[z]);
                shut += best / sqrt(1.0 + best * best);
            }
            open += (1.0 - params.y * shut / 4.0) * c.a;
        }
    outHeight = vec2(top, hangs * 3 >= S * S ? hang : 0.0) * params.z;   // a third of the pixel at least
    if (cover <= 0.0)
    {
        outColour = outMaterial = vec4(0.0);
        outNormal = vec4(0.5, 0.5, 1.0, 1.0);
        return;
    }
    open /= cover;
    wear /= cover;
    wear.x = wearDirt(wear.x * WearDirtRange + WearDirtLow + 0.55 * params.w * max(1.0 - open - 0.04, 0.0));
    outColour = vec4(toSrgb(rgb / cover), cover / float(S * S));
    outNormal = vec4(n / cover * 0.5 + 0.5, open);
    outMaterial = vec4(mat / cover, wear);
}
