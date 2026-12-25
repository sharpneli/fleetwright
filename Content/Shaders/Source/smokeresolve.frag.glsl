#version 450
#extension GL_GOOGLE_include_directive : require
// The smoke field over the scene (docs/battle/smoke.md Z5): the levels of the accumulation summed (each a B-spline
// bicubic of its level, four bilinear taps), alpha = 1 - e^(-tau), the tint the depth-weighted mean of the puffs'. The
// plain look: lit as the gun smoke is, a dome seen from above in the sky's and sea's ambient, the sun and the moon, and
// the point lights (flashes, fires, flares, beams: docs/visuals/night-lights.md Q10c), each from where the smoke under
// the pixel is: its place rebuilt from the view at a height (SmokeLitHeightM), lifted up the screen by the effects
// camera as the field draws it. Premultiplied, through the ships' shoulder.
// The world view's look over it (docs/visuals/hits-and-fires.md V2): stirred by a curl finer than the
// puffs (flow.glsl), its eddies turning over, fixed in the smoke itself (V4: read from where the smoke here came from,
// three layers in turn, each begun again before it's drawn out; as large as the smoke is, mild, gone soft as it ages); its thickness as relief, lit from the sun's side; its shadow on the
// sea and the decks; and thinned over the ships drawn (a mask: smokeclear.frag). All of it fades out on the table.
#define LIGHTS_BINDING 0
#include "Include/shiplight.glsl"
#define FLOW_TILE 5
#include "Include/flow.glsl"
#define FIELD_GONE 8.0   // smokefield.glsl's
const float DrawnOut = 0.4;   // the pattern's stretch (its gradient's square) it fades over

layout(set = 2, binding = 0) uniform sampler2D field;
layout(set = 2, binding = 1) uniform sampler2D clearing;
layout(set = 2, binding = 2) uniform sampler2D gone;   // how far the smoke's gone since each layer of the pattern began
layout(set = 2, binding = 4) uniform sampler2D third;  // the third layer's
layout(set = 2, binding = 3) uniform sampler2D from;   // its size then, and how long it's mixed

layout(set = 3, binding = 1) uniform Params
{
    vec4 sunL;    // xyz: toward the sun, east, north, up; w: the curl's push, cells a unit of slope
    vec4 moonL;   // xyz: toward the moon; w: the lowest level in use
    vec4 info;    // x: one past the highest level in use; y: an opacity gain; zw: level 0's size, texels
    vec4 pixView; // xy: 2 tan of the half fields over the target's pixels; zw: the tans (a pixel's ray off straight down)
    vec4 pixAt;   // x: the eye's altitude, m; y: the effects camera's screen metres north a metre up; z: the smoke's height, m; w: metres per pixel
    vec4 air;     // xy: the view's middle on the air's plane, m; w: the billows' gain (0 none)
    vec4 airJ;    // xy: that plane's place a metre east; zw: a metre north
    vec4 shares;  // xyz: the layers' shares
    vec4 flowO;   // xy, zw: the first two layers' own places, m
    vec4 flowP;   // xy: the third's
    vec4 world;   // x: the relief's gain; y: the shadow's; z: the share thinned over a ship; w: the shadow's smoke's height, m
};

layout(location = 0) in vec2 fragUv;
layout(location = 0) out vec4 outColor;

// the collapsed level's B-spline bicubic at a pixel, from four bilinear taps
vec4 smooth4(sampler2D tex, vec2 px)
{
    float lod = floor(moonL.w + 0.5);
    vec2 size = max(floor(info.zw / exp2(lod)), vec2(1.0));
    vec2 st = px / (2.0 * pixView.zw / pixView.xy) * size - 0.5, i = floor(st), f = st - i;
    vec2 f2 = f * f, f3 = f2 * f;
    vec2 w0 = (-f3 + 3.0 * f2 - 3.0 * f + 1.0) / 6.0, w1 = (3.0 * f3 - 6.0 * f2 + 4.0) / 6.0;
    vec2 w2 = (-3.0 * f3 + 3.0 * f2 + 3.0 * f + 1.0) / 6.0, w3 = f3 / 6.0;
    vec2 g0 = w0 + w1, g1 = w2 + w3;
    vec2 h0 = (i - 0.5 + w1 / g0) / size, h1 = (i + 1.5 + w3 / g1) / size;
    return g0.y * (g0.x * textureLod(tex, vec2(h0.x, h0.y), lod) + g1.x * textureLod(tex, vec2(h1.x, h0.y), lod))
         + g1.y * (g0.x * textureLod(tex, vec2(h0.x, h1.y), lod) + g1.x * textureLod(tex, vec2(h1.x, h1.y), lod));
}

vec4 fieldAt(vec2 px)
{
    return smooth4(field, px) * info.y;
}

// the smoke's stirring at a pixel, tau the smoke there: its push and slope turned to east and north; size: about its own, m
Stir stirAt(vec2 px, float tau, out float size)
{
    float t = max(tau / info.y, 2e-4);
    vec4 g = smooth4(gone, px) * (FIELD_GONE / t);
    vec4 was = smooth4(from, px) / t;
    vec2 way[3] = vec2[](g.xy, g.zw, smooth4(third, px).xy * (FIELD_GONE / t));
    vec2 place[3] = vec2[](flowO.xy, flowO.zw, flowP.xy);
    vec3 drawn;   // where smokes that went different ways lie over each other a layer is drawn out into rings: it's left out there
    for (int k = 0; k < 3; k++)
    {
        vec2 gx = dFdx(way[k]) / pixAt.w, gy = dFdy(way[k]) / pixAt.w;
        drawn[k] = dot(gx, gx) + dot(gy, gy);
    }
    size = exp2(max(was.x, max(was.y, was.z)));
    Stir s = Stir(vec2(0.0), 0.0, vec2(0.0));
    if ((air.w <= 0.0 && sunL.w <= 0.0) || tau < 1e-3)
        return s;
    vec2 m = (px * pixView.xy - pixView.zw) * pixAt.x;
    vec2 e = airJ.xy, n = airJ.zw, q = air.xy + e * m.x - n * m.y;
    float old = clamp(was.w, 0.0, 1.0), puffy = (1.0 - old) * smoothstep(0.4, 2.5, tau);
    for (int k = 0; k < 3; k++)
    {
        float w = shares[k] * exp(-drawn[k] / DrawnOut);
        if (w > 0.01)
            flowAdd(s, flowStir(q - e * way[k].x - n * way[k].y + place[k], was[k] + 0.7, old, puffy, pixAt.w, sunL.w), w);
    }
    s.push = vec2(dot(e, s.push), dot(n, s.push));
    s.slope = vec2(dot(e, s.slope), dot(n, s.slope));
    return s;
}

// the smoke's thickness as relief, m: it stands higher where there's more of it, rounding off
float thick(float tau)
{
    return 26.0 * log(1.0 + tau);
}

void main()
{
    // read from where the eddies' curl brought it, so its edges roll up into wisps and nothing's made or lost
    float size = 1.0;
    vec4 sum = fieldAt(gl_FragCoord.xy);
    Stir st = Stir(vec2(0.0), 0.0, vec2(0.0));
    vec2 px = gl_FragCoord.xy;
    if (sum.a >= 1e-3)   // most of the sea has none: only the shadow to look for there
    {
        st = stirAt(px, sum.a, size);
        px += vec2(st.push.x, -st.push.y) / pixAt.w;
        sum = fieldAt(px);
    }
    // mottled, the mean kept: as mild where it's thin as where it's thick, never torn to streaks of full smoke and none
    float tau = sum.a * max(1.0 + 1.4 * air.w * st.value, 0.25);
    tau *= 1.0 - world.z * textureLod(clearing, fragUv, 0.0).r;
    float alpha = 1.0 - exp(-tau);
    // its shadow: the smoke between here and the sun (its height's shift along the light, and up the screen as it's drawn)
    float shade = 0.0;
    vec3 toLight = sunL.xyz;
    if (world.y > 0.0 && toLight.z > 0.05)
    {
        vec2 off = toLight.xy / max(toLight.z, 0.3) * world.w + vec2(0.0, pixAt.y * world.w);
        shade = world.y * smoothstep(0.05, 0.25, toLight.z) * (1.0 - exp(-0.7 * fieldAt(gl_FragCoord.xy + vec2(off.x, -off.y) / pixAt.w).a));
    }
    if (alpha < 0.002 && shade < 0.004)
        discard;
    vec3 albedo = sum.rgb / max(sum.a, 1e-6);
    float sunLit = (max(sunL.z, 0.0) + 0.4) / 1.4, moonLit = (max(moonL.z, 0.0) + 0.4) / 1.4;
    float open = 1.0;   // the sky's share: less in the hollows
    if (world.x > 0.0 && alpha > 0.002)
    {
        // the slope toward the light, over a step of a few metres or pixels
        vec2 to = sunL.z > 0.02 ? sunL.xy : moonL.xy;
        float stepM = max(4.0, 3.0 * pixAt.w);
        vec2 way = normalize(to + vec2(1e-5));
        float there = fieldAt(px + vec2(way.x, -way.y) * stepM / pixAt.w).a;
        float slope = ((thick(there) - thick(sum.a)) / stepM + dot(st.slope, way) * (1.0 - exp(-sum.a))) * world.x;
        float lean = 1.0 - 0.55 * slope / sqrt(1.0 + slope * slope);   // rounding off, never cut
        // and its body as a whole: lit where it's open to the light, shaded by what of it stands between (over about its size)
        float reach = clamp(0.9 * size, 8.0, 150.0), low = 1.0 - 0.6 * clamp(max(sunL.z, moonL.z), 0.0, 1.0);
        float before = 0.6 * fieldAt(gl_FragCoord.xy + vec2(way.x, -way.y) * reach / pixAt.w).a
                     + 0.4 * fieldAt(gl_FragCoord.xy + vec2(way.x, -way.y) * 0.45 * reach / pixAt.w).a;
        lean *= mix(1.0, 1.18 * mix(1.0, exp(-0.55 * before), low), (1.0 - exp(-tau)) * min(world.x, 1.0));
        sunLit *= lean;
        moonLit *= lean;
        open = clamp(1.0 + 0.35 * world.x * st.value, 0.6, 1.3);
    }
    vec3 lit = nightSee(mix(seaAmb.rgb, skyAmb.rgb, 0.7) * open + sunRad.rgb * sunLit + moonRad.rgb * moonLit);   // the rods' view at night
    int nf = flashCount();
    if (nf > 0)
    {
        // the smoke under the pixel: the sea there (straight down, the pixel's ray off it), less the lift the effects
        // camera gives its height, up at that height
        vec2 s = gl_FragCoord.xy * pixView.xy - pixView.zw;
        vec3 here = pixAt.x * (-flashUp.xyz + s.x * flashEast.xyz - s.y * flashNorth.xyz)
                  + flashUp.xyz * pixAt.z - flashNorth.xyz * (pixAt.z * pixAt.y);
        vec3 art = vec3(0.0);
        for (int i = 0; i < nf; i++)
        {
            vec3 lw;
            vec3 rad = flashAt(i, here, lw);
            art += rad * (max(dot(lw, flashUp.xyz), 0.0) + 0.4) / 1.4;
        }
        lit += lightResponse(art);   // the eye's response to artificial light
    }
    vec3 c = linearToSrgb(shoulder(albedo * lit, look.z));
    outColor = vec4(hazeCoded(c) * alpha, alpha) + (1.0 - alpha) * hazePremul(vec4(0.0, 0.0, 0.0, shade));
}
