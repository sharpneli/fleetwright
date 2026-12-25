#version 450
#extension GL_GOOGLE_include_directive : require
// A fire's flames (docs/visuals/hits-and-fires.md "The flames as a volume"): one body over the whole of what burns, its bed
// a disc on the deck, standing up the screen through the effects camera and leaning in the wind, marched from its top down.
// The flame is noise that rises through it, cut by a threshold that grows with height, so it's whole over the bed and
// tears into tongues above; its soot covers what's behind it (premultiplied, not screened: by day a flame that only adds
// light washes out on a pale deck). Over the flames the soot cools to the smoke that joins them to the field's plume.
// A jet (a magazine burning up the ways it opened: gas driven out, not a pool's flame drawn in) is the same body opening as it
// goes, whole over its first half and torn to billows above, faster, ending in the propellant's yellow-brown smoke.
// The instances are the jets' (magazine_jet.vert), read so: seg x how much wider the flame is at its tip than at its bed, in
// bed's radii (0: a fire), zw the flames' tip, drawn; shape x the
// bed's radius, m, y how black its smoke is (0-1), z the heat at the root, w at the tip; look x its strength, y the
// clock, s, z the flames' length, m, w how far the smoke is drawn over them, in their lengths.
#define LIGHTS_BINDING 0
#include "Include/shiplight.glsl"
#include "Include/magazine.glsl"

struct Jet
{
    vec4 base, seg, shape, look, quad;
};

layout(std430, set = 2, binding = 0) readonly buffer Jets { Jet jets[]; };

layout(set = 3, binding = 1) uniform Params
{
    vec4 sunL;
    vec4 moonL;
    vec4 shadowL;
    vec4 misc;    // y: metres per pixel; w: display units per cd/m^2
    vec4 fireK;   // x: the cold temperature, K; y: the hot
    vec4 more;    // z: how far the hottest fire's hue whitens; w: the least a flame shows of white, by day
};

layout(location = 0) in vec2 fragLoc;
layout(location = 1) flat in int fragIndex;

layout(location = 0) out vec4 outColor;

const int Steps = 36;   // most of them in the flames, where the detail is
const vec3 Warm = vec3(1.0, 0.70, 0.27) / 0.7329;   // its hottest: a sooty flame is yellow, never white

vec3 flameLight(float heat)
{
    float kel = mix(fireK.x, fireK.y, clamp(heat, 0.0, 1.0));
    vec3 ch = magChroma(kel);
    ch /= dot(ch, vec3(0.2126, 0.7152, 0.0722));
    ch = mix(ch, Warm, more.z * smoothstep(1350.0, 1950.0, kel));
    float y = shoulder(lightResponse(vec3(min(misc.w * magLuminance(kel), 200.0))), look.z).x;
    vec3 rgb = ch * max(y, more.w * (0.35 + 0.65 * heat));
    return rgb / max(max(rgb.r, max(rgb.g, rgb.b)), 1.0);
}

// a burning jet, marched down its axis only where this pixel's line runs through its cone
vec4 blowlamp(Jet j, float dither, vec3 white, vec3 glow)
{
    vec2 t = j.seg.zw;
    float r = j.shape.x, k = j.seg.x, len = max(j.look.z, 0.5), top = 1.0 + j.look.w, tl = max(length(t), 0.01);
    vec2 al = t / tl;
    float along = dot(fragLoc, al), wide = 1.35 * r;
    float lo = max((along - wide) / (tl + wide * k), 0.0), hi = min((along + wide) / max(tl - wide * k, 0.3 * tl), top);
    if (hi <= lo)
        return vec4(0.0);
    float cell = 0.55 * r + 0.25, rise = 6.0 * sqrt(len) * j.look.y;
    float fine = 1.0 - smoothstep(0.25, 0.6, misc.y / cell);
    const int N = 28;
    float dh = (hi - lo) / float(N), side = dot(fragLoc, vec2(-al.y, al.x)) / r;   // how far off its axis this pixel's line runs
    vec3 c = vec3(0.0);
    float a = 0.0;
    for (int i = 0; i < N && a < 0.98; i++)
    {
        float h = hi - (float(i) + 0.25 + 0.5 * dither) * dh;
        float open = 1.0 + k * h;
        vec2 q = (fragLoc - t * h) / open;   // the cone unrolled: its eddies grow with it
        float e = length(q) / r;
        if (e > 1.35)
            continue;
        float up = len / k * log(open) - rise;
        vec3 nq = vec3(q, 0.55 * up) / cell + j.base.w * 97.0;
        float n = splashNoise(nq);
        n = mix(n, 0.6 * n + 0.4 * splashNoise(nq * vec3(2.3, 2.3, 1.9) + 13.0), fine);
        float in01 = 1.0 - e * e;
        float f = clamp(4.0 * (n - 0.30 - 0.42 * h * h + 0.5 * in01), 0.0, 1.0) * (1.0 - smoothstep(0.8, 1.15, h + 0.5 * (0.5 - n)));
        float s = clamp(2.5 * (n - 0.42 + 0.4 * in01), 0.0, 1.0) * smoothstep(0.45, 0.95, h) * (1.0 - smoothstep(0.6, 1.0, h / top));
        float path = dh * len / open;   // the gas thins as it opens
        float af = 1.0 - exp(-1.2 * f * path), as = 1.0 - exp(-0.5 * s * path);
        c += (1.0 - a) * as * (vec3(0.45, 0.37, 0.22) * 0.6 * white + glow * vec3(0.5, 0.36, 0.2) * exp(-3.0 * max(h - 0.7, 0.0)));
        a += (1.0 - a) * as;
        // its core hottest, by the line's way through it and not the skin it meets first (the skin alone was one flat orange)
        float core = max(1.0 - side * side / (open * open), 0.0);
        float heat = mix(j.shape.z, j.shape.w, clamp(h, 0.0, 1.0)) * clamp(0.15 + 0.75 * core + 1.1 * (n - 0.5), 0.0, 1.15);
        c += (1.0 - a) * af * mix(flameLight(heat), vec3(1.0, 0.92, 0.68), 0.8 * smoothstep(0.75, 1.1, heat));   // cordite burns white-hot, where a sooty flame can't
        a += (1.0 - a) * af;
    }
    return vec4(c, a);
}

void main()
{
    Jet j = jets[fragIndex];
    vec2 t = j.seg.zw;
    float r = j.shape.x, len = max(j.look.z, 0.5), top = 1.0 + j.look.w;
    float cell = 0.34 * r + 0.25, rise = 1.6 * sqrt(9.81 * 2.0 * r) * j.look.y * 0.55;
    float fine = 1.0 - smoothstep(0.25, 0.6, misc.y / cell);
    vec3 white = skyAmb.rgb + sunRad.rgb * max(sunL.z, 0.0) * 0.6 + moonRad.rgb * max(moonL.z, 0.0);
    vec3 soot = mix(vec3(0.2, 0.19, 0.18), vec3(0.045, 0.04, 0.036), j.shape.y);
    vec3 glow = flameLight(0.25);
    float dither = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    vec3 c = vec3(0.0);
    float a = 0.0;
    if (j.seg.x > 0.0)
    {
        vec4 b = blowlamp(j, dither, white, glow);
        c = b.rgb;
        a = b.a;
    }
    else
    for (int i = 0; i < Steps && a < 0.98; i++)
    {
        // steps closing up toward the bed: u falls 1 to 0, h = top u^1.6
        float u1 = 1.0 - float(i) / float(Steps), u0 = max(1.0 - float(i + 1) / float(Steps), 0.0);
        float h1 = top * pow(u1, 1.6), h0 = top * pow(u0, 1.6), dh = h1 - h0;
        float h = mix(h1, h0, 0.25 + 0.5 * dither);
        // drawn in toward its axis over the bed (the air it pulls in), then opening again as smoke
        float w = r * (h < 1.0 ? 1.0 - 0.45 * h : 0.55 + 0.5 * (h - 1.0));
        vec2 q = fragLoc - t * h;
        float e = length(q) / w;
        if (e > 1.35)
            continue;
        // the seats: what burns is patches on the bed, not all of it, and the flames over them lick downwind
        float seat = splashNoise(vec3((q + 0.35 * t * h) / (0.55 * r) , 0.15 * j.look.y) + j.base.w * 31.0);
        vec2 al = length(t) > 0.01 ? normalize(t) : vec2(0.0, 1.0);
        vec2 lick = vec2(dot(q, vec2(-al.y, al.x)), 0.5 * dot(q, al) - 0.35 * rise);
        vec3 nq = vec3(lick, 0.4 * (h * len - rise)) / cell + j.base.w * 97.0;
        float n = splashNoise(nq);
        n = mix(n, 0.62 * n + 0.38 * splashNoise(nq * vec3(2.3, 2.3, 1.7) + 13.0), fine);
        float in01 = 1.0 - e * e;
        float f = clamp(4.5 * (n - (0.42 + 0.30 * h) + 0.22 * in01 + 0.55 * (seat - 0.5)), 0.0, 1.0) * (1.0 - smoothstep(0.95, 1.25, h));
        float s = clamp(2.5 * (n - 0.40 + 0.35 * in01), 0.0, 1.0) * smoothstep(0.2, 0.8, h) * (1.0 - smoothstep(0.55, 1.0, h / top));
        float path = dh * max(len, r);
        float af = 1.0 - exp(-1.5 * f * path), as = 1.0 - exp(-(0.45 + 0.5 * j.shape.y) * s * path);
        // the smoke first (it's over the flame at its height), then the flame
        vec3 lit = soot * white + glow * soot * 2.5 * exp(-2.5 * max(h - 0.6, 0.0));
        c += (1.0 - a) * as * lit;
        a += (1.0 - a) * as;
        float heat = mix(j.shape.z, j.shape.w, clamp(h, 0.0, 1.0)) * (0.25 + 0.75 * f) * (0.7 + 0.6 * n);
        c += (1.0 - a) * af * flameLight(heat);
        a += (1.0 - a) * af;
    }
    a *= j.look.x;
    if (a < 0.004)
        discard;
    vec3 rgb = linearToSrgb(c * j.look.x / a);
    outColor = hazePremul(vec4(rgb * a, a));
}
