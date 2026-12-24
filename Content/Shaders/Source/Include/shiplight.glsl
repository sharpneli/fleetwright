// The ships' light (docs/visuals/ship-lighting.md), included by the sprite shaders: a sprite's pixel shaded in linear
// light from the sun, the moon and a hemisphere's ambient (sky above, sea below), with a standard BRDF (Lambert; GGX,
// Schlick's Fresnel, Smith's height-correlated visibility; roughness widened by Toksvig from the mipped normal's
// length; an analytic sky for what gloss and metal reflect), then back to the frame's sRGB-coded values through a soft
// shoulder, so a glint rolls off instead of clipping. PBR-inspired: the lights are set by eye (ShipLight.cs,
// LightTable), not in physical units. Directions are in the sprite's frame: x along the quad's u (the bow), y along
// its v (starboard), z up; the including shader makes them per vertex. Define LIGHTS_BINDING (the fragment uniform
// slot) before including.

layout(set = 3, binding = LIGHTS_BINDING) uniform Lights
{
    vec4 sunRad;    // rgb: the sun's light, linear (0 when down); w: the ships' gain by day
    vec4 moonRad;   // rgb: the moon's
    vec4 skyAmb;    // rgb: the ambient from above; w: the light's level, sRGB-coded (a flat white deck), for unlit constants
    vec4 seaAmb;    // rgb: the ambient from below; w: the horizon's brightness over the zenith's (the analytic sky)
    vec4 look;      // x: 1 lit, 0 flat (the albedo as drawn), 2-5 debug views (normal, AO, roughness, metallic); y: a
                    // scale on the materials' roughness; z: the shoulder's knee; w: specular
    // the point lights (docs/visuals/muzzle-flashes.md F4): the flashes' (muzzle flashes, bursts, magazines), then the
    // fires' (docs/visuals/hits-and-fires.md I4), then the night's (flares and beams: docs/visuals/night-lights.md Q10b)
    vec4 flashInfo;     // x: how many (0-24); y: where the night's start
    vec4 flashEast;     // xyz: east at the view's centre, Earth-fixed (for shaders in a local frame)
    vec4 flashNorth;    // xyz: north there
    vec4 flashUp;       // xyz: up there
    vec4 flashPos[24];  // xyz: metres from the eye, Earth-fixed; w: its size, m (the falloff softened inside it)
    vec4 flashRad[24];  // rgb: its intensity, display units x m^2 (a white surface facing it d away is lit by rgb / d^2)
    vec4 flashDir[24];  // a spot's (a beam's): xyz its axis, Earth-fixed; w: 1 / sigma^2 of its Gaussian (0: all round)
    // the haze between the eye and the sea (docs/visuals/haze.md; Map/HazeLook.cs), the world view's alone
    vec4 haze;          // x: its optical depth straight down from the eye to the sea (0: none); y: the slab's backscatter
    vec4 hazeView;      // xy: 2 tan of the half fields over the target's pixels; zw: the tans (a pixel's slant)
    vec4 hazeLight;     // rgb: the light on a level white deck (sun, moon, sky; at night the sea's night light), linear
    vec4 hazeSea;       // rgb: the sea's mean from above (by day the ambient from below, at night the night sea as drawn)
    // the eye at night (docs/visuals/night-lights.md decision 2)
    vec4 night;         // x: how much of the natural light's colour goes to the rods' grey-blue; yzw: their tint
    vec4 respond;       // x: the eye's knee for artificial light, display units (0: linear)
};

int flashCount()
{
    return int(flashInfo.x + 0.5);
}

// the first of the night's lights (flares and beams), which light the water's body too
int nightStart()
{
    return int(flashInfo.y + 0.5);
}

// light i at p (metres from the eye, Earth-fixed): toward it, l (unit, Earth-fixed), and its light there in the lights'
// units; a spot's by its Gaussian about its axis (e^(-theta^2 / 2 sigma^2), theta^2 ~ 2 (1 - cos theta))
vec3 flashAt(int i, vec3 p, out vec3 l)
{
    vec3 d = flashPos[i].xyz - p;
    float s = flashPos[i].w, d2 = dot(d, d);
    l = d * inversesqrt(max(d2, 1e-6));
    vec3 rad = flashRad[i].rgb / (d2 + s * s);
    float k = flashDir[i].w;
    return k > 0.0 ? rad * exp(-(1.0 + dot(l, flashDir[i].xyz)) * k) : rad;
}

// The eye at night (docs/visuals/night-lights.md decision 2, Purkinje): what the natural light (sun, moon, sky) shows,
// linear, as the rods see it as the light falls: their luminance (blues brighter, reds dark) in a grey-blue. Applied to
// the natural light alone; artificial lights (flashes, fires, beams, flares) are added after it and keep their colour.
// The twin of ShipLights.NightSee.
vec3 nightSee(vec3 c)
{
    return night.x <= 0.0 ? c : mix(c, night.yzw * dot(c, vec3(0.03, 0.55, 0.42)), night.x);
}

// The eye's response to artificial light (docs/visuals/night-lights.md Q10f, LightTable.LightKnee): what the lights put
// on a pixel (light falling on it, or light it sends: a flash, a beam's glow, a star), display units, linear up to the
// knee (a multiple of the natural light's white deck) and logarithmic above, a * ln(1 + y / a) on its luminance, its hue
// kept. By day the knee is far over any light; on a dark night it brings the thousandfold down, the faint glows kept.
vec3 lightResponse(vec3 d)
{
    float a = respond.x, y = dot(d, vec3(0.2126, 0.7152, 0.0722));
    return a <= 0.0 || y <= 1e-6 ? d : d * (a * log(1.0 + y / a) / y);
}

// a sprite's normal + AO texel (biased xyz, AO in a; ReliefMaps) as its normal, not renormalised: the mips average
// it, and how much shorter than 1 it came out is how varied the surface under the pixel is (Toksvig, in shipShade)
vec3 unpackNormal(vec4 t)
{
    return t.xyz * 2.0 - 1.0;
}

// a material texel (roughness, metallic premultiplied by the colour's coverage a; DrawList.WithMaterials) as the two
vec2 unpackMaterial(vec4 m, float a)
{
    return a > 0.0 ? clamp(m.rg / a, 0.0, 1.0) : vec2(1.0, 0.0);
}

// Karis's analytic fit of the split-sum environment BRDF: the specular's scale and bias on f0
vec2 envBrdf(float roughness, float nv)
{
    vec4 r = roughness * vec4(-1.0, -0.0275, -0.572, 0.022) + vec4(1.0, 0.0425, 1.04, -0.04);
    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    return vec2(-1.04, 1.04) * a004 + r.zw;
}

// the analytic sky round a ship, by the reflected ray's z: zenith, the brighter haze at the horizon, the sea below,
// blurred toward the hemisphere's average as roughness spreads the reflection
vec3 skyAt(vec3 r, vec3 n, float roughness)
{
    vec3 horizon = mix(skyAmb.rgb, vec3(dot(skyAmb.rgb, vec3(0.3333))), 0.5) * seaAmb.w;
    vec3 env = r.z >= 0.0 ? mix(horizon, skyAmb.rgb, smoothstep(0.0, 0.7, r.z)) : mix(horizon, seaAmb.rgb, smoothstep(0.0, 0.25, -r.z));
    return mix(env, mix(seaAmb.rgb, skyAmb.rgb, n.z * 0.5 + 0.5), roughness);
}

vec3 srgbToLinear(vec3 c)
{
    c = clamp(c, 0.0, 1.0);
    return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c));
}

vec3 linearToSrgb(vec3 c)
{
    c = clamp(c, 0.0, 1.0);
    return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
}

// identity up to the knee k, then an exponential approach to 1 (the slope continuous at k)
vec3 shoulder(vec3 x, float k)
{
    return min(x, vec3(k)) + (1.0 - k) * (1.0 - exp(-max(x - k, 0.0) / (1.0 - k)));
}

// the shoulder on the brightest channel, the others kept in proportion, going to white as it's overexposed: a coloured
// surface lit far past white (the sea's blue under a flare against a night-adapted eye) rolls off to its own hue and then
// to white, not to the cyan a shoulder a channel makes of it (docs/visuals/night-lights.md Q10b)
vec3 shoulderHue(vec3 x, float k)
{
    float m = max(x.r, max(x.g, x.b));
    if (m <= k)
        return x;
    float r = shoulder(vec3(m), k).x;
    return mix(x * (r / m), vec3(r), smoothstep(1.0, 8.0, m));
}

// The haze between the eye and the sea (docs/visuals/haze.md), on what a world-view shader puts out: a level slab whose
// optical depth straight down is haze.x, slanting with the pixel's ray (times 1 / cos of its angle off straight down).
// What shows is the scene times e^-tau (the contrast's loss: Koschmieder's law, the lookouts' own haze), the slab's
// backscatter of the light on it, R = gamma tau / (1 + gamma tau) (two-stream, conservative: no light lost), and the
// sea's light scattered on through it, the rest, 1 - R - e^-tau, of the sea's mean (hazeSea). At night both lights are
// the sea's own, so the haze sinks into the night sea's colour (docs/visuals/haze.md). The scene
// and everything over it are at the sea's distance: the tallest effects are under 2% of the eye's height.
float hazeTau()
{
    vec2 s = gl_FragCoord.xy * hazeView.xy - hazeView.zw;
    return haze.x * sqrt(1.0 + dot(s, s));
}

// a linear colour seen through the haze
vec3 hazeLinear(vec3 c)
{
    if (haze.x <= 0.0)
        return c;
    float tau = hazeTau(), t = exp(-tau), g = haze.y * tau, r = g / (1.0 + g);
    return c * t + hazeLight.rgb * r + hazeSea.rgb * max(1.0 - r - t, 0.0);
}

// the same on a colour as the frame holds it (sRGB-coded; not clamped over 1, for the shoulder's glints), dithered by
// half a level of 8 bits: the haze's slant is a few levels across the screen, and a calm sea showed it as rings
vec3 hazeCoded(vec3 c)
{
    if (haze.x <= 0.0)
        return c;
    vec3 k = max(c, 0.0);
    vec3 h = hazeLinear(mix(k / 12.92, pow((k + 0.055) / 1.055, vec3(2.4)), step(0.04045, k)));
    float ign = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));   // interleaved gradient noise
    return mix(h * 12.92, 1.055 * pow(h, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, h)) + (ign - 0.5) / 255.0;
}

// on a premultiplied colour over the scene: what it covers is hazed too, so a shadow's black becomes the haze's own
// light over its share
vec4 hazePremul(vec4 p)
{
    return haze.x <= 0.0 || p.a <= 0.0 ? p : vec4(hazeCoded(p.rgb / p.a) * p.a, p.a);
}

// the share of a light added over the scene that comes through the haze (a flash's glow, a jet's fire)
float hazeThrough()
{
    return haze.x <= 0.0 ? 1.0 : exp(-hazeTau());
}

// the specular BRDF times pi (the lights are in units where a matte white surface facing one returns it)
vec3 specularPi(vec3 n, vec3 v, vec3 l, float nl, float a, vec3 f0)
{
    vec3 h = normalize(v + l);
    float nv = max(dot(n, v), 1e-4), nh = max(dot(n, h), 0.0), vh = max(dot(v, h), 0.0);
    float a2 = a * a, d = nh * nh * (a2 - 1.0) + 1.0;
    float vis = 0.5 / (nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2) + 1e-6);
    vec3 f = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
    return (a2 / (d * d)) * vis * f;   // D = a2 / (pi d^2), times pi
}

// A pixel's colour, sRGB-coded and not premultiplied, from its albedo as drawn (sRGB-coded): n its normal as
// unpacked (a mip's shortened average: Toksvig widens the roughness by it), v toward the eye, lSun and lMoon toward
// the lights (unit, in the sprite's frame); its material's roughness and metallic; ambient occlusion. Flat (look.x
// 0): the albedo as drawn; the debug views show one input as grey (the normal biased, as colour; the roughness as
// shaded, Toksvig's and the scale's included). spec scales the specular and the sky's reflection (0: under the sea).
// extra: more light on the diffuse alone, already by its cosine (the flashes' lights), through the eye's response.
vec3 shipShade(vec3 albedoSrgb, vec3 n, vec3 v, vec3 lSun, vec3 lMoon, float roughness, float metallic, float ao, float spec, vec3 extra)
{
    if (look.x < 0.5)
        return albedoSrgb;
    // Toksvig, by the von Mises-Fisher fit (Han et al.): the normals' spread under the pixel, kappa from the average's
    // length, adds 2 / kappa to alpha squared. The 8-bit encoding's own error (under half a percent) is let through.
    float len = min(length(n) + 0.004, 1.0);
    n = len > 1e-3 ? n / length(n) : vec3(0.0, 0.0, 1.0);
    float a2 = pow(clamp(roughness * look.y, 0.0, 1.0), 4.0);
    if (len < 1.0)
        a2 += 2.0 * (1.0 - len * len) / (3.0 * len - len * len * len);
    a2 = clamp(a2, 4e-6, 1.0);
    float rough = sqrt(sqrt(a2));
    if (look.x > 1.5)
    {
        int view = int(look.x + 0.5);
        return view == 2 ? n * 0.5 + 0.5 : vec3(view == 3 ? ao : view == 4 ? rough : metallic);
    }
    vec3 albedo = srgbToLinear(albedoSrgb);
    vec3 diffuse = albedo * (1.0 - metallic);
    vec3 f0 = mix(vec3(0.04), albedo, metallic);
    float a = sqrt(a2);
    vec3 c = diffuse * mix(seaAmb.rgb, skyAmb.rgb, n.z * 0.5 + 0.5) * ao;
    // the sky's reflection: what keeps metal from going black with no cube map
    float nv = max(dot(n, v), 1e-4);
    vec2 ab = envBrdf(rough, nv);
    c += spec * look.w * skyAt(reflect(-v, n), n, rough) * (f0 * ab.x + ab.y) * ao;
    float nl = dot(n, lSun);
    if (nl > 0.0)
        c += (diffuse + spec * look.w * specularPi(n, v, lSun, nl, a, f0)) * sunRad.rgb * nl;
    nl = dot(n, lMoon);
    if (nl > 0.0)
        c += (diffuse + spec * look.w * specularPi(n, v, lMoon, nl, a, f0)) * moonRad.rgb * nl;
    c = nightSee(c) * sunRad.w + diffuse * lightResponse(extra);
    return linearToSrgb(shoulder(c, look.z));
}

vec3 shipShade(vec3 albedoSrgb, vec3 n, vec3 v, vec3 lSun, vec3 lMoon, float roughness, float metallic, float ao, float spec)
{
    return shipShade(albedoSrgb, n, v, lSun, lMoon, roughness, metallic, ao, spec, vec3(0.0));
}

vec3 shipShade(vec3 albedoSrgb, vec3 n, vec3 v, vec3 lSun, vec3 lMoon, float roughness, float metallic, float ao)
{
    return shipShade(albedoSrgb, n, v, lSun, lMoon, roughness, metallic, ao, 1.0);
}
