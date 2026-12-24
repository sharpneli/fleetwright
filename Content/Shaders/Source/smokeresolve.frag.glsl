#version 450
#extension GL_GOOGLE_include_directive : require
// The smoke field over the scene (docs/battle/smoke.md Z5): the levels of the accumulation summed (each a B-spline
// bicubic of its level, four bilinear taps), alpha = 1 - e^(-tau), the tint the depth-weighted mean of the puffs'. The
// plain look: lit as the gun smoke is, a dome seen from above in the sky's and sea's ambient, the sun and the moon, and
// the point lights (flashes, fires, flares, beams: docs/visuals/night-lights.md Q10c), each from where the smoke under
// the pixel is: its place rebuilt from the view at a height (SmokeLitHeightM), lifted up the screen by the effects
// camera as the field draws it. Premultiplied, through the ships' shoulder.
// The world view's look over it (docs/visuals/hits-and-fires.md V2): stirred by a curl finer than the
// puffs (flow.glsl), fixed in the air's frame, its eddies turning over; its thickness as relief, lit from the sun's side; its shadow on the
// sea and the decks; and thinned over the ships drawn (a mask: smokeclear.frag). All of it fades out on the table.
#define LIGHTS_BINDING 0
#include "Include/shiplight.glsl"
#include "Include/flow.glsl"

layout(set = 2, binding = 0) uniform sampler2D field;
layout(set = 2, binding = 1) uniform sampler2D clearing;

layout(set = 3, binding = 1) uniform Params
{
    vec4 sunL;    // xyz: toward the sun, east, north, up; w: the curl's push, cells a unit of slope
    vec4 moonL;   // xyz: toward the moon; w: the lowest level in use
    vec4 info;    // x: one past the highest level in use; y: an opacity gain; zw: level 0's size, texels
    vec4 pixView; // xy: 2 tan of the half fields over the target's pixels; zw: the tans (a pixel's ray off straight down)
    vec4 pixAt;   // x: the eye's altitude, m; y: the effects camera's screen metres north a metre up; z: the smoke's height, m; w: metres per pixel
    vec4 air;     // xy: the view's middle on the air's plane, m; z: the eddies' clock, radians; w: the billows' gain (0 none)
    vec4 airJ;    // xy: that plane's place a metre east; zw: a metre north
    vec4 world;   // x: the relief's gain; y: the shadow's; z: the share thinned over a ship; w: the shadow's smoke's height, m
};

layout(location = 0) in vec2 fragUv;
layout(location = 0) out vec4 outColor;

// a level's B-spline bicubic at uv, from four bilinear taps
vec4 bspline(vec2 uv, float lod, vec2 size)
{
    vec2 st = uv * size - 0.5, i = floor(st), f = st - i;
    vec2 f2 = f * f, f3 = f2 * f;
    vec2 w0 = (-f3 + 3.0 * f2 - 3.0 * f + 1.0) / 6.0, w1 = (3.0 * f3 - 6.0 * f2 + 4.0) / 6.0;
    vec2 w2 = (-3.0 * f3 + 3.0 * f2 + 3.0 * f + 1.0) / 6.0, w3 = f3 / 6.0;
    vec2 g0 = w0 + w1, g1 = w2 + w3;
    vec2 h0 = (i - 0.5 + w1 / g0) / size, h1 = (i + 1.5 + w3 / g1) / size;
    return g0.y * (g0.x * textureLod(field, vec2(h0.x, h0.y), lod) + g1.x * textureLod(field, vec2(h1.x, h0.y), lod))
         + g1.y * (g0.x * textureLod(field, vec2(h0.x, h1.y), lod) + g1.x * textureLod(field, vec2(h1.x, h1.y), lod));
}

// the smoke at a pixel, its levels summed
vec4 fieldAt(vec2 px)
{
    vec4 sum = vec4(0.0);
    vec2 uv = px / (2.0 * pixView.zw / pixView.xy);
    int levels = int(info.x + 0.5);
    for (int l = int(moonL.w + 0.5); l < levels; l++)
        sum += bspline(uv, float(l), max(floor(info.zw / exp2(float(l))), vec2(1.0)));
    return sum * info.y;
}

// the smoke at a pixel, stirred: read from where the eddies' curl brought it (five octaves of cells, 64 m and down, each
// gone before its cells are a few pixels wide), so its edges roll up into wisps and nothing's made or lost; n: the
// billows about 0, carried by the same curl, and their height, m
vec4 stirred(vec2 px, out vec2 n)
{
    n = vec2(0.0);
    if (air.w <= 0.0 && sunL.w <= 0.0)
        return fieldAt(px);
    vec2 m = (px * pixView.xy - pixView.zw) * pixAt.x, push = vec2(0.0);
    vec2 q = air.xy + airJ.xy * m.x - airJ.zw * m.y;
    float w = 0.55;
    for (int i = 0; i < 5; i++)
    {
        float oct = 6.0 - float(i), seen = smoothstep(2.0, 6.0, exp2(oct) / pixAt.w);
        if (seen <= 0.0)
            break;
        flowOctave(q, oct, air.z, w * seen, sunL.w, push, n);
        w *= 0.66;
    }
    vec2 moved = vec2(dot(airJ.xy, push), dot(airJ.zw, push));   // back to east and north
    return fieldAt(px + vec2(moved.x, -moved.y) / pixAt.w);
}

// the smoke's thickness as relief, m: it stands higher where there's more of it, rounding off
float thick(float tau, float high)
{
    return 26.0 * log(1.0 + tau) + high * (1.0 - exp(-tau));
}

void main()
{
    vec2 n;
    vec4 sum = stirred(gl_FragCoord.xy, n);
    // torn at its edges, only mottled inside; the mean kept
    float tau = sum.a * max(1.0 + air.w * n.x * mix(2.2, 1.0, smoothstep(0.3, 2.0, sum.a)), 0.0);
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
        vec2 at = gl_FragCoord.xy + vec2(way.x, -way.y) * stepM / pixAt.w;
        vec2 nTo;
        float there = stirred(at, nTo).a;
        float slope = (thick(there, nTo.y) - thick(sum.a, n.y)) / stepM * world.x;
        float lean = 1.0 - 0.55 * slope / sqrt(1.0 + slope * slope);   // rounding off, never cut
        sunLit *= lean;
        moonLit *= lean;
        open = clamp(1.0 + 0.35 * world.x * n.x, 0.6, 1.3);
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
