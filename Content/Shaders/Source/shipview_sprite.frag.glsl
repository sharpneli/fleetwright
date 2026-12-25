#version 450
#extension GL_GOOGLE_include_directive : require
// Ship viewer: a baked sprite (premultiplied alpha), lit as on the map (Include/shiplight.glsl; the eye straight
// above), or a turret's shadow, cast by its own height map (Include/shipshadow.glsl). A turret
// takes the hull's shadow at its roof's height (drawn after the hull's shadow pass); a casemate is hidden where the
// hull stands over its cover.
layout(location = 0) in vec2 fragUv;
layout(location = 1) in vec2 fragShip;

layout(set = 2, binding = 0) uniform sampler2D spriteTex;
layout(set = 2, binding = 1) uniform sampler2D heightTex;
layout(set = 2, binding = 2) uniform sampler2D normalTex;   // the sprite's normal + AO
layout(set = 2, binding = 3) uniform sampler2D materialTex; // its roughness, metallic, dirt and rust, by the colour's coverage
layout(set = 2, binding = 4) uniform sampler2D ownTex;      // a turret's own height map, over its foot (the hull: unused)
layout(set = 2, binding = 5) uniform sampler2D casterTex;   // the height map of the turret that can shade it
layout(set = 2, binding = 6) uniform sampler2D ceilTex;     // the hull's height map's ceilings (Include/shipshadow.glsl)

layout(set = 3, binding = 0) uniform Params
{
    vec4 p;       // x: mip level (< 0: by the hardware), y: 1 = a turret's shadow, z: how worn she is, 0-1 (a turret's shadow: how tall it is, m), w: the turret's roof, m (0: the hull)
    vec4 hmap;    // height map uv = ship metres * xy + zw
    vec4 sunL;    // xyz: toward the sun, in the quad's frame (x along u, y along v, z up)
    vec4 moonL;   // xyz: toward the moon
    vec4 shadow;  // the shadows' light: xy toward it (ship-local), z tan(elevation), w opacity
    vec4 march;   // the hull's shadow: x step, m; y steps (0: none); z softness, m; w the height map's mip level
    vec4 frame;   // a turret's shadow: the turret's uv (0, 0) corner and u edge, ship metres; a turret: x the height the
                  // hull covers it from (0: nothing does)
    vec4 caster;  // the turret that can shade this one: its frame, as above
    vec4 heights; // x: how tall this turret is, m; y, z: that one's roof (0: none) and height
};

#define LIGHTS_BINDING 1
#include "Include/shiplight.glsl"
#include "Include/shipshadow.glsl"
#include "Include/shipwear.glsl"

layout(location = 0) out vec4 outColour;

void main()
{
    if (p.y > 0.5)
    {
        // a turret's shadow: the quad is a box down-light of it
        float h = surfaceHeight(heightTex, hmap, fragShip, march.w);
        float a = turretShadow(ownTex, fragShip, h, p.w, p.z, shadow.xy, shadow.z, frame, march.w, march.z);
        if (a <= 0.0)
            discard;
        float hs = hullShadow(heightTex, ceilTex, hmap, fragShip, h, shadow.xy, shadow.z, march);
        outColour = vec4(0.0, 0.0, 0.0, shadowOver(a, hs, shadow.w));
        return;
    }
    if (p.w > 0.0 && frame.x > 0.0 && shadowHeight(heightTex, hmap, fragShip, 0.0) >= frame.x)
        discard;   // a casemate, under the deck over it
    vec4 c = p.x < 0.0 ? texture(spriteTex, fragUv) : textureLod(spriteTex, fragUv, p.x);
    vec3 rgb = c.a > 0.0 ? c.rgb / c.a : vec3(0.0);
    const vec3 up = vec3(0.0, 0.0, 1.0);
    vec4 nt = p.x < 0.0 ? texture(normalTex, fragUv) : textureLod(normalTex, fragUv, p.x);
    vec4 mt = p.x < 0.0 ? texture(materialTex, fragUv) : textureLod(materialTex, fragUv, p.x);
    vec2 mat = unpackMaterial(mt, c.a);
    if (c.a > 0.0)
        applyWear(rgb, mat.x, mt.ba / c.a, p.z);
    rgb = shipShade(rgb, unpackNormal(nt), up, sunL.xyz, moonL.xyz, mat.x, mat.y, nt.a);
    if (p.w > 0.0 && march.x > 0.0)   // a turret, in the hull's shadow at its roof's height, in its own or in a higher turret's
    {
        vec2 dir = mat2(dFdx(fragUv), dFdy(fragUv)) * (inverse(mat2(dFdx(fragShip), dFdy(fragShip))) * shadow.xy);
        float shade = turretSelfShadow(ownTex, fragUv, dir, shadow.z);
        if (heights.y > 0.0)
            shade = max(shade, turretShadow(casterTex, fragShip, p.w - heights.x + turretHeight(ownTex, fragUv), heights.y, heights.z,
                shadow.xy, shadow.z, caster, march.w, march.z));
        if (march.y > 0.0)
            shade = max(shade, hullShadow(heightTex, ceilTex, hmap, fragShip, p.w, shadow.xy, shadow.z, march));
        rgb *= 1.0 - shade * shadow.w;
    }
    outColour = vec4(rgb * c.a, c.a);
}
