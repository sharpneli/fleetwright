#version 450
#extension GL_GOOGLE_include_directive : require
// Ships on the map: a baked sprite (premultiplied alpha, mipmapped, sampled by the hardware), a turret's shadow (cast
// by its own height map: Include/shipshadow.glsl), the icon tinted (the sea over its deck as it
// settles: docs/visuals/battle-marks.md M4), or a
// scorch over a wrecked part (on the ship only: where the height map has something). Damage (docs/battle/fighting.md
// 4.4, docs/visuals/ship-lighting.md L5): a turret's tint multiplies into its albedo by its alpha, and its soot makes it
// rough, bare of metal and darker in its hollows; with the sea's plane on, the hull shows tilted by its slopes (each
// point shifted by its height toward the low end and side: the trim and list, read back through the height map; the
// turrets' and scorches' quads are shifted on the CPU) and lit in its tilted frame (the vertex shader turns the
// lights), and what's under the sea is drowned, faint and green-dark by its depth and with no glint, with a pale wash
// along the new waterline. The hull, the turrets and the scorches are lit (Include/shiplight.glsl: the sprite's normal
// and AO from its relief, its material from the look's; a scorch on the hull's relief, matte and sooty); the
// silhouettes and the icons are not. A turret takes the hull's shadow at its roof's height (drawn after the hull's
// shadow pass, which it would otherwise get at the height under it). A casemate is under the deck over it: hidden where
// the hull stands over its cover. Shadows are by the heights over the sea's plane (Include/shipshadow.glsl).
layout(location = 0) in vec2 fragUv;
layout(location = 1) in vec2 fragShip;
layout(location = 2) flat in vec4 fragMode;
layout(location = 3) flat in vec4 fragSun;
layout(location = 4) flat in vec4 fragMarch;
layout(location = 5) flat in vec4 fragHmap;
layout(location = 6) flat in vec4 fragTint;
layout(location = 7) flat in vec4 fragSea;
layout(location = 8) flat in vec3 fragLightSun;
layout(location = 9) flat in vec3 fragLightMoon;
layout(location = 10) in vec3 fragEye;
layout(location = 11) flat in float fragSoot;
layout(location = 12) in vec3 fragPos;
layout(location = 13) flat in vec3 fragAxisU;
layout(location = 14) flat in vec3 fragAxisV;
layout(location = 15) flat in vec4 fragClip;
layout(location = 16) flat in vec4 fragLook;
layout(location = 17) flat in vec4 fragCaster;

layout(set = 2, binding = 0) uniform sampler2D spriteTex;
layout(set = 2, binding = 1) uniform sampler2D heightTex;
layout(set = 2, binding = 2) uniform sampler2D normalTex;   // the sprite's normal + AO (an icon: unused)
layout(set = 2, binding = 3) uniform sampler2D materialTex; // its roughness, metallic, dirt and rust, by the colour's coverage
layout(set = 2, binding = 4) uniform sampler2D ownTex;      // a turret's own height map, over its foot (the others: unused)
layout(set = 2, binding = 5) uniform sampler2D casterTex;   // the height map of the turret that can shade it
layout(set = 2, binding = 6) uniform sampler2D ceilTex;     // the hull's height map's ceilings (Include/shipshadow.glsl)

layout(location = 0) out vec4 outColour;

#define LIGHTS_BINDING 0
#define SHIP_CLIP
#include "Include/shiplight.glsl"
#include "Include/shipshadow.glsl"
#include "Include/shipwear.glsl"
#include "Include/bakenoise.glsl"

// the flashes' light on a normal in the quad's frame (docs/visuals/muzzle-flashes.md F4), by its cosine; the hull's
// tilt left out
vec3 flashLit(vec3 n)
{
    int nf = flashCount();
    if (nf == 0)
        return vec3(0.0);
    n = normalize(n);
    vec3 fz = cross(fragAxisV, fragAxisU), sum = vec3(0.0);
    for (int i = 0; i < nf; i++)
    {
        vec3 lw;
        vec3 rad = flashAt(i, fragPos, lw);
        sum += rad * max(dot(n, vec3(dot(lw, fragAxisU), dot(lw, fragAxisV), dot(lw, fz))), 0.0);
    }
    return sum;
}

// how a burn varies over her, 0-1 about 0.5: at 2.5, 0.8 and 0.25 m, each gone when the pixels are wider than it
float burnNoise(vec2 p, float pxM)
{
    return 0.5 * vnoise(p * 0.4) + 0.3 * mix(vnoise(p * 1.25 + 17.0), 0.5, smoothstep(0.3, 0.9, pxM))
        + 0.2 * mix(vnoise(p * 4.0 + 41.0), 0.5, smoothstep(0.1, 0.3, pxM));
}

// how far p is outside a tear's edge, m (< 0: in it): plating tears panel by panel, a box with corners rounded by up to 3 m, so a
// shell's hole is round
float tearEdge(vec2 p, vec2 open)
{
    float r = min(min(open.x, open.y), 3.0);
    vec2 d = abs(p) - open + r;
    return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r;
}

float heightAt(vec2 ship)
{
    return shadowHeight(heightTex, fragHmap, ship, 0.0);
}

// how far under the sea's plane a point h over the waterline is (< 0: over it)
float depthAt(vec2 at, float h)
{
    return fragSea.w > 0.5 ? seaAt(fragSea, at) - h : -1.0;
}

// premultiplied colour under the sea's plane: drowned by its depth there
vec4 drown(vec4 c, float depth)
{
    if (fragSea.w < 0.5)
        return c;
    if (depth > 0.0)
    {
        float k = exp(-depth / 1.5);
        vec3 rgb = mix(vec3(0.04, 0.10, 0.12) * skyAmb.w * c.a, c.rgb, 0.45 * k);
        return vec4(rgb, c.a) * (0.03 + 0.62 * k);
    }
    float wash = 1.0 - smoothstep(0.0, 0.35, -depth);
    return vec4(mix(c.rgb, vec3(0.85, 0.9, 0.9) * skyAmb.w * c.a, 0.45 * wash), c.a);
}

// what's under the sea shows no glint: the specular gone over the first few centimetres down
float specAt(float depth)
{
    return 1.0 - smoothstep(0.0, 0.05, depth);
}

// the icon's coverage at a point of its hull's uv: none outside the hull's rectangle (the texture's end columns aren't
// empty, and clamping would smear them into the padding), faded over a pixel (du: the uv a pixel)
float iconAt(vec2 u, vec2 du)
{
    vec2 e = clamp(min(u, 1.0 - u) / max(du, vec2(1e-6)) + 0.5, 0.0, 1.0);
    return texture(spriteTex, u).a * e.x * e.y;
}

void main()
{
    shipClip = fragClip;
    float opacity = fragMode.y;
    vec2 px = fwidth(fragShip);   // ship metres a pixel: shownAt's step
    float pxM = max(px.x, px.y);
    if (fragMode.x > 4.5)
    {
        // a part thrown off her (docs/visuals/destruction.md D4): her sprite where it stood, only what stands over its foot (z:
        // its foot over the waterline), lit in the quad's frame; sooted by the gas that threw it
        vec2 uvp = fragShip * fragHmap.xy + fragHmap.zw;
        if (shadowHeight(heightTex, fragHmap, fragShip, 0.0) < fragMode.z)
            discard;
        vec4 c = texture(spriteTex, uvp);
        vec3 rgb = c.a > 0.0 ? c.rgb / c.a : vec3(0.0);
        rgb *= 0.55;
        vec4 nt = texture(normalTex, uvp);
        rgb = shipShade(rgb, unpackNormal(nt), normalize(fragEye), fragLightSun, fragLightMoon, 1.0, 0.0, nt.a, 1.0, flashLit(unpackNormal(nt)));
        outColour = hazePremul(vec4(rgb * c.a, c.a)) * opacity;
        return;
    }
    if (fragMode.x > 2.5)
    {
        // a scorch: on the hull's point that shows here (tilted, as the hull), its relief, matte and sooty
        vec2 at = shownAt(heightTex, fragHmap, fragShip, fragSea, pxM);
        float h = heightAt(at);
        if (h <= 0.05)
            discard;
        // what burnt is her own deck, as it shows here: its planks, plates and gear stay under the soot
        vec2 uvh = at * fragHmap.xy + fragHmap.zw;
        vec4 bc = texture(spriteTex, uvh);
        vec3 deck = bc.a > 0.0 ? bc.rgb / bc.a : vec3(0.3);
        vec4 mt = texture(materialTex, uvh);
        float rough = unpackMaterial(mt, bc.a).x;
        if (bc.a > 0.0)
            applyWear(deck, rough, mt.ba / bc.a, fragLook.x);
        // the quad's size, m, and this point in it from its middle
        vec2 size = vec2(length(vec2(dFdx(fragShip.x), dFdy(fragShip.x))) / max(length(vec2(dFdx(fragUv.x), dFdy(fragUv.x))), 1e-9),
            length(vec2(dFdx(fragShip.y), dFdy(fragShip.y))) / max(length(vec2(dFdx(fragUv.y), dFdy(fragUv.y))), 1e-9));
        vec2 q = (fragUv - 0.5) * 2.0;
        float n = burnNoise(at, pxM), hole = 0.0, burnt;
        vec3 albedo;
        if (fragMode.x > 3.5)
        {
            // a shell's mark or torn plating (docs/visuals/hits-and-fires.md I3, docs/visuals/destruction.md D2): soot thrown out in
            // rays, a torn edge, bare steel along its lip, and what's under her deck; z: the hole's share of the quad. All in
            // metres off the hole's edge, so a wide tear is ragged by the hand's breadth too, not in lobes
            vec2 seed = floor((fragShip - 0.5 * q * size) * 3.0) * 1.37;
            vec2 p = 0.5 * q * size, half_ = 0.5 * size, open = fragMode.z * half_;
            float narrow = min(open.x, open.y), spill = max(min(half_.x - open.x, half_.y - open.y), 0.05);
            float off = tearEdge(p, open);
            vec2 dir = length(p) > 1e-3 ? normalize(p) : vec2(1.0, 0.0);
            float ray = 0.6 * vnoise(dir * 2.5 + seed) + 0.4 * vnoise(dir * 7.0 + seed + 31.0);
            ray = mix(ray, n, smoothstep(4.0, 10.0, max(half_.x, half_.y)));   // no one burst's rays round a wide tear
            float reach = 0.5 + 0.5 * ray, out_ = off / spill;
            burnt = (1.0 - smoothstep(0.3 * reach, reach, out_ + 0.4 * (n - 0.5))) * (1.0 - smoothstep(0.85, 1.0, out_)) * fragTint.a;
            albedo = deck * 0.16 + fragTint.rgb * (0.2 + 0.4 * n);
            if (fragMode.z > 0.0)
            {
                float grain = clamp(0.5 * narrow, 0.15, 1.5), aa = max(pxM, 0.02);
                float tear = off + min(0.28 * narrow, 0.8) * (1.2 * vnoise(p / grain + seed) + 0.8 * vnoise(p / (0.35 * grain) + seed + 3.0) - 0.8);
                hole = 1.0 - smoothstep(-aa, 0.0, tear);
                float lipM = 0.12 + 0.1 * ray, lip = (1.0 - smoothstep(0.5 * lipM, lipM, tear))
                    * smoothstep(0.35, 0.6, vnoise(p / (1.5 * grain) + seed + 19.0)) * (1.0 - smoothstep(0.1, 0.3, pxM));
                albedo = mix(albedo, vec3(0.40, 0.37, 0.34), 0.7 * lip);
                burnt = max(burnt, lip);
                // under the deck: dark, the sun on the deck below where it reaches in; her beams across a wide hole, some gone
                float reached = 1.0 - smoothstep(-0.5, 0.0, tearEdge(p + fragSun.xy * 2.4 / max(fragSun.z, 0.3), open));
                vec3 inside = vec3(0.075, 0.062, 0.052) * (0.5 + n) * (0.6 + 0.9 * reached);
                float wide = smoothstep(1.0, 2.5, narrow) * (1.0 - smoothstep(0.12, 0.4, pxM));
                float beam = 1.0 - smoothstep(0.07, 0.07 + max(pxM, 0.03), abs(fract(at.x / 1.2) - 0.5) * 1.2);
                float girder = 1.0 - smoothstep(0.12, 0.12 + max(pxM, 0.03), abs(fract(at.y / 3.6) - 0.5) * 3.6);
                beam *= smoothstep(0.45, 0.55, vnoise(vec2(floor(at.x / 1.2) * 5.3, at.y * 0.35)));
                girder *= smoothstep(0.35, 0.45, vnoise(vec2(at.x * 0.3, floor(at.y / 3.6) * 7.7)));
                inside = mix(inside, vec3(0.17, 0.135, 0.11) * (0.6 + 0.8 * n), wide * max(beam, girder));
                albedo = mix(albedo, inside, hole);
            }
        }
        else
        {
            // a wrecked part: burnt on what stands over its foot (z), in patches when damaged, whole when destroyed, the paint
            // gone to rust and primer here and there
            float inM = min(min(fragUv.x, 1.0 - fragUv.x) * size.x, min(fragUv.y, 1.0 - fragUv.y) * size.y);
            float rim = 0.7 * (1.0 - smoothstep(0.0, 1.5, inM));
            burnt = max(smoothstep(0.0, 0.35, fragTint.a + 1.6 * (n - 0.5) - 0.35 - rim), 0.65 * fragTint.a) * smoothstep(fragMode.z, fragMode.z + 0.4, h);
            float bare = smoothstep(0.52, 0.68, burnNoise(at * 0.7 + 53.0, pxM));
            albedo = mix(deck * mix(0.5, 0.2, fragTint.a) + 0.012, fragTint.rgb * (0.35 + 0.5 * n), 0.45 * bare);
        }
        vec4 nt = texture(normalTex, uvh);
        float depth = depthAt(at, h);
        vec3 rgb = shipShade(albedo, unpackNormal(nt), normalize(fragEye), fragLightSun, fragLightMoon, 1.0, 0.0,
            nt.a * (1.0 - 0.3 * burnt) * (1.0 - 0.3 * hole), specAt(depth), flashLit(unpackNormal(nt)));
        vec4 c = vec4(rgb, 1.0) * max(burnt, hole);
        outColour = hazePremul(drown(c, depth)) * opacity;
        return;
    }
    if (fragMode.x > 0.5 && fragMode.x < 1.5)
    {
        // a turret's shadow: the quad is a box down-light of it, the tint its frame, z its roof's height over the waterline and
        // w how tall it is. The receiver is the hull's point that shows here, the turret where it stands untilted, both by
        // their heights over the sea's plane.
        vec2 at = shownAt(heightTex, fragHmap, fragShip, fragSea, pxM);
        vec4 frame = vec4(fragTint.xy - fragMode.z * fragSea.yz, fragTint.zw);
        float h = surfaceHeight(heightTex, fragHmap, at, fragMarch.w);
        vec2 mid = frame.xy + 0.5 * (frame.zw + vec2(-frame.w, frame.z));
        float over = overSea(fragSea, at, h), roof = fragMode.z - seaAt(fragSea, mid);
        float a = turretShadow(ownTex, at, over, roof, fragMode.w, fragSun.xy, fragSun.z, frame, fragMarch.w, fragMarch.z);
        if (a <= 0.0)
            discard;
        float hs = hullShadow(heightTex, ceilTex, fragHmap, at, h, fragSun.xy, fragSun.z, fragMarch, fragSea);
        outColour = hazePremul(vec4(0.0, 0.0, 0.0, shadowOver(a, hs, fragSun.w) * opacity));
        return;
    }
    vec2 uv = fragUv, at = fragShip;
    if (fragMode.x < 0.5 && fragMode.z <= 0.0 && fragSea.w > 0.5)
    {
        // the hull tilted (its trim and list): the point that shows here
        at = shownAt(heightTex, fragHmap, fragShip, fragSea, pxM);
        uv = at * fragHmap.xy + fragHmap.zw;
        if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0))))
            discard;
    }
    if (fragMode.x < 0.5 && fragMode.w > 0.0 && heightAt(shownAt(heightTex, fragHmap, fragShip, fragSea, pxM)) >= fragMode.w)
        discard;   // a casemate, under the deck over it: hidden where the hull that shows here stands over its cover
    // a piece of her: what's past the cut isn't there, and the torn edge is charred (docs/visuals/destruction.md D5-D6)
    float inside = fragMode.x < 0.5 ? clipInside(at) : 1e30;
    if (inside < 0.0)
        discard;
    float charred = 1.0 - smoothstep(0.0, 1.2 + 0.25 * fragClip.z, inside);
    if (fragMode.x > 1.5)
    {
        // the icon, in a quad padded for its casing and glow (z, w: the padding's share along and across; soot: the
        // casing's width in px, plus 100 when selected; docs/map-ui/symbols.md Y3)
        vec2 pad = fragMode.zw;
        vec2 hu = (fragUv - pad) / (1.0 - 2.0 * pad);
        vec2 du = fwidth(hu);   // the hull's uv a pixel
        float casing = mod(fragSoot, 100.0);
        bool selected = fragSoot >= 100.0;
        vec4 c = vec4(1.0, 1.0, 1.0, iconAt(hu, du));
        // with the sea over its deck (march: how far the sea stands over the deck amidships, its rise to the bow and to
        // starboard, m; w on), what's under goes faint and sea-dark, with a pale wash along the edge
        vec3 rgb = fragTint.rgb;
        float a = fragTint.a * c.a;
        if (fragMarch.w > 0.5)
        {
            float over = fragMarch.x + fragMarch.y * (2.0 * hu.x - 1.0) + fragMarch.z * (2.0 * hu.y - 1.0);
            float aa = max(fwidth(over), 1e-4);
            float under = clamp(over / aa + 0.5, 0.0, 1.0), wash = 1.0 - clamp(abs(over) / (1.5 * aa), 0.0, 1.0);
            rgb = mix(rgb, vec3(0.16, 0.27, 0.34), 0.7 * under);
            rgb = mix(rgb, vec3(0.9, 0.95, 1.0), 0.6 * wash);
            a *= 1.0 - 0.6 * under;
        }
        // the casing: the hull's coverage spread by its width (eight taps), dark under the icon; the glow: wider and soft
        float spread = 0.0, glow = 0.0;
        for (int i = 0; i < 8; i++)
        {
            vec2 dir = vec2(cos(float(i) * 0.785398), sin(float(i) * 0.785398));
            spread = max(spread, iconAt(hu + dir * du * casing, du));
            if (selected)
                glow += 0.65 * iconAt(hu + dir * du * (casing + 1.5), du) + 0.35 * iconAt(hu + dir * du * (casing + 3.5), du);
        }
        vec4 icon = vec4(rgb, 1.0) * a;
        vec4 rim = vec4(0.035, 0.05, 0.06, 1.0) * (0.6 * fragTint.a * max(spread - c.a, 0.0));
        vec4 halo = vec4(fragTint.rgb, 1.0) * (0.45 * fragTint.a * max(glow / 8.0 - spread, 0.0));
        vec4 under = rim + halo * (1.0 - rim.a);
        outColour = (icon + under * (1.0 - icon.a)) * opacity;
    }
    else
    {
        vec4 c = texture(spriteTex, uv);
        vec3 rgb = c.a > 0.0 ? c.rgb / c.a : vec3(0.0);   // the albedo as drawn, sRGB-coded
        vec4 mt = texture(materialTex, uv);
        vec2 mat = unpackMaterial(mt, c.a);
        if (c.a > 0.0)
            applyWear(rgb, mat.x, mt.ba / c.a, fragLook.x);
        if (fragTint.a > 0.0)
            rgb = mix(rgb, rgb * fragTint.rgb, fragTint.a);
        rgb = mix(rgb, vec3(0.05, 0.045, 0.04), 0.85 * charred);
        // a ship out of sight goes gray: soot's 0-1, plus 2 per 32nd of gray
        float grayed = floor(fragSoot / 2.0), soot = fragSoot - 2.0 * grayed;
        rgb = mix(rgb, vec3(dot(rgb, vec3(0.3, 0.59, 0.11))), grayed / 32.0);
        vec4 nt = texture(normalTex, uv);
        mat = mix(mat, vec2(1.0, 0.0), soot);
        // a turret stands as high as its roof, where it stands untilted
        vec2 own = fragMode.z > 0.0 ? fragShip - fragMode.z * fragSea.yz : at;
        float depth = depthAt(own, max(heightAt(at), fragMode.z));
        rgb = shipShade(rgb, unpackNormal(nt), normalize(fragEye), fragLightSun, fragLightMoon, mat.x, mat.y, nt.a * (1.0 - 0.4 * soot),
            specAt(depth), flashLit(unpackNormal(nt)));
        if (fragMode.z > 0.0 && fragMarch.x > 0.0)   // a turret, in the hull's shadow at its roof's height, in its own or in a
                                                     // higher turret's
        {
            vec2 dir = mat2(dFdx(fragUv), dFdy(fragUv)) * (inverse(mat2(dFdx(fragShip), dFdy(fragShip))) * fragSun.xy);
            float shade = turretSelfShadow(ownTex, uv, dir, fragSun.z);
            if (fragLook.z > 0.0)
                shade = max(shade, turretShadow(casterTex, own, fragMode.z - fragLook.y + turretHeight(ownTex, uv), fragLook.z, fragLook.w,
                    fragSun.xy, fragSun.z, fragCaster, fragMarch.w, fragMarch.z));
            if (fragMarch.y > 0.0)
                shade = max(shade, hullShadow(heightTex, ceilTex, fragHmap, own, fragMode.z, fragSun.xy, fragSun.z, fragMarch, fragSea));
            rgb *= 1.0 - shade * fragSun.w;
        }
        outColour = hazePremul(drown(vec4(rgb * c.a, c.a), depth)) * opacity;   // through the haze (docs/visuals/haze.md); the icons are the table's
    }
}
