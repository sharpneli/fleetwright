#version 450
#extension GL_GOOGLE_include_directive : require
// A gun smoke puff (docs/visuals/muzzle-flashes.md F6; research/vfx/muzzle-flash-smoke-research.md 5.4, 7.4): its
// vertical optical depth tau = A / (2 pi sigma^2) exp(-r^2 / 2 sigma^2), the same Gaussian a sight line would read,
// billowed by noise fixed to the puff (its mean kept, so the coverage stays honest) and drawn as alpha 1 - e^-tau.
//  - mode 0, the puff: lit by the sky, the sun and the moon (a dome seen from above, wrapped, its far side from the
//    light a little darker), and by the flashes' lights; white (salts, the water fog) or a little warm near the muzzle
//    for nitrocellulose powders, whitening over ~5 s. Premultiplied, through the ships' shoulder.
//  - mode 1, its shadow on the sea and the decks: black at the shadows' opacity times its (smooth) alpha.
#define LIGHTS_BINDING 0
#include "Include/shiplight.glsl"
#include "Include/flow.glsl"

struct Puff
{
    vec4 centre, shape, light, tint, shadow, stem, air, mat, own;
};

layout(std430, set = 2, binding = 0) readonly buffer Puffs { Puff puffs[]; };

layout(set = 3, binding = 1) uniform Params
{
    vec4 sunL;    // xyz: toward the sun, east, north, up; w: metres per pixel
    vec4 moonL;   // xyz: toward the moon
    vec4 smokeLook;   // x: the opacity cap; y: the youth's time, s; z: the stretch along the bore; w: the young billows
    vec4 smokeMotion; // x: the churn; y: the warp; z: the eddies' clock, radians; w: the curl's push
    vec4 shares;      // xyz: the pattern's layers' shares
};

layout(location = 0) in vec2 fragLoc;
layout(location = 1) flat in int fragIndex;
layout(location = 2) flat in int fragMode;

layout(location = 0) out vec4 outColor;

const float TwoPi = 6.2831853;

// how young the puff is, 1 at its birth
float youth(Puff p)
{
    return exp(-p.light.y / smokeLook.y);
}

// the puff's smooth optical depth at d (east, north, from its centre), as drawn: while young stretched along the bore
// (the gas jet carried it there), its area kept; and capped, tau / (1 + tau / cap), so a thick young core isn't a solid
// ball (old, thin smoke is untouched). blur widens it (the shadow's penumbra).
float smoothTau(Puff p, vec2 d, float blur)
{
    float s = p.shape.x * blur;
    vec2 b = vec2(p.tint.w, p.shadow.w);
    float st = 1.0 + smokeLook.z * youth(p) * length(b);
    vec2 u = length(b) > 0.5 ? normalize(b) : vec2(1.0, 0.0);
    float sa = s * sqrt(st), sc = s / sqrt(st);
    float da = dot(d, u), dc = dot(d, vec2(-u.y, u.x));
    float peak = p.shape.y / (TwoPi * sa * sc);
    float tau = exp(-0.5 * (da * da / (sa * sa) + dc * dc / (sc * sc))) * peak;
    // the stem (an effect): while the jet runs, gas joins the puff back to the muzzle, tapering toward it
    if (p.stem.z > 0.0)
    {
        vec2 t = p.stem.xy;
        float f = clamp(dot(d, t) / max(dot(t, t), 1e-6), 0.0, 1.0);
        vec2 off = d - f * t;
        float r = s * mix(0.8, 0.15, f);
        tau = max(tau, 0.8 * p.stem.z * peak * exp(-0.5 * dot(off, off) / (r * r)));
    }
    return tau / (1.0 + tau / smokeLook.x);
}

// and billowed, their mean 1. The billows churn (an effect: the user, 2026-10-15, a fixed pattern read as a brick
// leaving the barrel): the noise turns over fast at first and slower as the puff ages, warped by a second noise, so they
// roll; while young they're smaller than the puff and grow slower than it, so it gains billows rather than magnifying
// them, and old smoke's are the size of the puff. The finer octave only where its cells are big enough on the screen.
float tauAt(Puff p, vec2 d)
{
    // a trail's puff (a fire's, a funnel's), and any other once it's older: one pattern for all of them, fixed in the smoke
    // (V4: air, own.xy: where its middle was, mat: how small it was, when each of the pattern's three layers began), its cells about
    // the puff's size: each its own, overlapping puffs averaged to a smooth cone, and an old puff alone was a smooth disc
    float together = 0.0;
    if (p.own.z > 0.0)
    {
        float s = log2(max(p.shape.x, 1.0)) + 1.0, puffy = (1.0 - p.mat.w) * smoothstep(0.4, 2.5, smoothTau(p, d, 1.0));
        vec2 place[3] = vec2[](p.air.xy, p.air.zw, p.own.xy);
        Stir st = Stir(vec2(0.0), 0.0, vec2(0.0));
        for (int k = 0; k < 3; k++)
            if (shares[k] > 0.01)
                flowAdd(st, flowStir(place[k] + d * p.mat[k], s + log2(p.mat[k]), p.mat.w, puffy, sunL.w, smokeMotion.z, 1.6 * smokeMotion.w), shares[k]);
        together = smoothTau(p, d + st.push, 1.0) * max(1.0 + 1.3 * st.value, 0.25);   // read from where the curl brought it
        if (p.own.z >= 1.0)
            return together;
    }
    float s = p.shape.x, y = youth(p), age = p.light.y;
    float cell = mix(s / 1.3, 0.9 * pow(s, 0.8), y);
    float churn = p.centre.w * 17.0 + smokeMotion.x * log(1.0 + age / 0.4);
    vec2 q2 = d / cell + p.centre.w * 61.0;
    // three octaves of flow noise in the puff's own frame, their gradients turned by the churn, each carried by the curl of
    // those above it; the finest only where its cells are big enough on the screen
    float fine = smoothstep(6.0, 16.0, cell / sunL.w), n = 0.0, w = 0.6, c = 2.4;
    vec2 push = vec2(0.0);
    for (int i = 0; i < 3; i++)
    {
        vec3 f = flowNoise((q2 + push) / c + float(i) * 13.7, 0.25 * churn * (1.0 + float(i)));
        push += smokeMotion.y * 0.12 * w * c * vec2(f.z, -f.y);
        n += w * f.x * (i == 2 ? fine : 1.0);
        w *= 0.5;
        c *= 0.45;
    }
    n = 0.5 + 0.6 * n;
    d += 0.5 * (1.0 - y) * push * cell;
    // the billows' contrast, raised while young (it tears into lobes), mostly at the edge (lobes out of a cloud, only a
    // mottling inside), their mean kept where it can be; never quite empty (small round holes through a white puff
    // read as dark dirt from above)
    float k = (1.1 + smokeLook.w * y) * mix(0.35, 1.0, smoothstep(0.3, 1.6, length(d) / s));
    return mix(smoothTau(p, d, 1.0) * max(1.0 + k * (n - 0.5), 0.3), together, p.own.z);
}

// how much of the smoke round d lies toward the light (h toward it) rather than away: 0 on the near side, up to 1 on
// the far side; a share, so a thick puff's centre isn't darkened by its depth. The smooth Gaussian alone (no billows:
// the noise is most of a puff's cost)
float farSide(Puff p, vec2 d, vec2 h)
{
    float s2 = 2.0 * p.shape.x * p.shape.x;
    float toward = exp(-dot(d + h, d + h) / s2), away = exp(-dot(d - h, d - h) / s2);
    return clamp((toward - away) / (toward + away + 1e-3), 0.0, 1.0);
}

void main()
{
    Puff p = puffs[fragIndex];
    if (fragMode == 1)
    {
        // the shadow: the smooth Gaussian is enough under a puff's billows, softened (a penumbra, and the light the
        // billows let through); faint while the puff is young (seen through its holes from above it read as dirt)
        float a = 0.7 * (1.0 - 0.8 * youth(p)) * (1.0 - exp(-smoothTau(p, fragLoc, 1.3) * (1.0 - smoothstep(0.7 * p.shape.w, p.shape.w, length(fragLoc))))) * p.shadow.z;
        if (a < 0.002)
            discard;
        outColor = hazePremul(vec4(0.0, 0.0, 0.0, a));   // the haze over the shadow (docs/visuals/haze.md)
        return;
    }
    // faded to nothing inside the quad (it ends where the smooth depth is down to a few percent: cut there, a wide old
    // puff showed its box's edges)
    float rim = 1.0 - smoothstep(0.7 * p.shape.w, p.shape.w, length(fragLoc));
    if (rim * smoothTau(p, fragLoc, 1.1) < 0.008)
        discard;   // nothing to see here, billowed or not: its noise isn't worth working out
    float tau = tauAt(p, fragLoc) * rim;
    float alpha = 1.0 - exp(-tau);
    if (alpha < 0.002)
        discard;
    // the light: the sky's and sea's ambient, and the sun and the moon on the puff as a dome seen from above (its
    // normal tilting out with the distance from its centre, wrapped), its far side from the light a little darker (two
    // taps, a sigma apart); the flashes' lights from where they are
    float s = p.shape.x;
    vec3 nrm = normalize(vec3(fragLoc / s * 0.6, 1.0));
    vec2 sunH = normalize(sunL.xy + vec2(1e-5)) * s * 0.5, moonH = normalize(moonL.xy + vec2(1e-5)) * s * 0.5;
    float sunLit = (max(dot(nrm, sunL.xyz), 0.0) + 0.4) / 1.4 * (1.0 - 0.4 * (1.0 - sunL.z) * farSide(p, fragLoc, sunH));
    float moonLit = (max(dot(nrm, moonL.xyz), 0.0) + 0.4) / 1.4 * (1.0 - 0.4 * (1.0 - moonL.z) * farSide(p, fragLoc, moonH));
    vec3 lit = nightSee(mix(seaAmb.rgb, skyAmb.rgb, 0.7) + sunRad.rgb * sunLit + moonRad.rgb * moonLit);   // the rods' view at night
    int nf = flashCount();
    if (nf > 0)
    {
        vec3 here = p.centre.xyz + flashEast.xyz * fragLoc.x + flashNorth.xyz * fragLoc.y + flashUp.xyz * p.light.x;
        vec3 art = vec3(0.0);
        for (int i = 0; i < nf; i++)
        {
            vec3 lw;
            art += 0.5 * flashAt(i, here, lw);
        }
        lit += lightResponse(art);   // the eye's response to artificial light
    }
    vec3 albedo = mix(mix(p.tint.rgb, vec3(0.9), p.light.z), vec3(0.92), p.light.w);
    vec3 c = linearToSrgb(shoulder(albedo * lit, look.z));
    outColor = vec4(hazeCoded(c) * alpha, alpha);
}
