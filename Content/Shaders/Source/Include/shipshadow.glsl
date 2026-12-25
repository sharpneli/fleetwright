// Ship shadows, shared by the map's and the viewer's sprite and shadow shaders (docs/visuals/ship-lighting.md, step
// S): the hull's shadow from its height map, and a turret's from its own. The height map's red x 63.75 m is
// the height above the waterline of the tallest solid, a column up from the sea; its green the top of what hangs clear
// over it (a yard, a mast's legs and top, a rangefinder's arms: docs/visuals/sprite-rework.md R5), 0 for nothing, with
// light under it. The shadows' light (the stronger of sun and moon) comes as toLight, a unit
// vector toward it on the deck (ship-local), and tanEl, the tangent of its elevation. A ship settled, heeled or
// trimmed (sea: the sea's plane over its waterline in its own frame, z at the origin and the slopes along and across;
// w the tallest column over the waterline, m, when on, 0 when off) casts and takes its shadows by the heights over
// that plane: what's under it casts none, and the sea's surface over a drowned deck is what takes them (the light's
// direction stays the level one: close enough).

#ifdef SHIP_CLIP
// A piece of a ship (docs/visuals/destruction.md D5-D6: broken in two, an end come off): only her stretch from x lo to x hi
// is there, its cut ragged across her beam by z m at most (w: on). Set by the shader's main before anything reads a height:
// past the cut the height map reads as the sea, so nothing there shows, casts or takes a shadow.
vec4 shipClip = vec4(-1e30, 1e30, 0.0, 0.0);

float clipNoise(float t)
{
    float i = floor(t), f = fract(t);
    float a = fract(sin(i * 127.1) * 43758.5453), b = fract(sin((i + 1.0) * 127.1) * 43758.5453);
    return mix(a, b, f * f * (3.0 - 2.0 * f));
}

// How far inside her stretch the point q is, m (< 0: cut away; huge when there's no cut)
float clipInside(vec2 q)
{
    if (shipClip.w < 0.5)
        return 1e30;
    float r = shipClip.z;
    float lo = shipClip.x + r * (0.65 * clipNoise(q.y * 0.9 + 3.1) + 0.35 * clipNoise(q.y * 3.7 + 11.0));
    float hi = shipClip.y - r * (0.65 * clipNoise(q.y * 0.9 + 17.3) + 0.35 * clipNoise(q.y * 3.7 + 29.0));
    return min(q.x - lo, hi - q.x);
}
#endif

// The height map at ship-local metres q (hmap: uv = q * xy + zw), 0 off the map (and past a cut, SHIP_CLIP).
float shadowHeight(sampler2D heightTex, vec4 hmap, vec2 q, float lod)
{
#ifdef SHIP_CLIP
    if (clipInside(q) < 0.0)
        return 0.0;
#endif
    vec2 huv = q * hmap.xy + hmap.zw;
    if (any(lessThan(huv, vec2(0.0))) || any(greaterThan(huv, vec2(1.0))))
        return 0.0;
    return textureLod(heightTex, huv, lod).r * 63.75;
}

// How thick what hangs is taken to be, and how wide: the sun's half degree washes a thin thing's shadow out as it falls
// further. Metres.
const float HangThick = 0.5, HangWide = 1.0;

// What hangs clear at ship-local metres q, its top over the waterline, 0 for nothing: the texel itself, as a height between
// a yard's and nothing's would be a thing that isn't there.
float hangHeight(sampler2D heightTex, vec4 hmap, vec2 q, float lod)
{
#ifdef SHIP_CLIP
    if (clipInside(q) < 0.0)
        return 0.0;
#endif
    vec2 huv = q * hmap.xy + hmap.zw;
    if (any(lessThan(huv, vec2(0.0))) || any(greaterThanEqual(huv, vec2(1.0))))
        return 0.0;
    int k = clamp(int(lod + 0.5), 0, textureQueryLevels(heightTex) - 1);
    return texelFetch(heightTex, ivec2(huv * vec2(textureSize(heightTex, k))), k).g * 63.75;
}

// The height of what shows at q: what hangs there, or the solid.
float surfaceHeight(sampler2D heightTex, vec4 hmap, vec2 q, float lod)
{
    float hang = hangHeight(heightTex, hmap, q, lod);
    return hang > 0.0 ? hang : shadowHeight(heightTex, hmap, q, lod);
}

// The sea's plane over the waterline at ship-local q (0 when off).
float seaAt(vec4 sea, vec2 q)
{
    return sea.w > 0.5 ? sea.x + dot(sea.yz, q) : 0.0;
}

// How high a point h over the waterline (by the height map: 0 is off the hull, the sea) stands over the sea's plane at
// q: the sea's own surface, and whatever is under it, at 0.
float overSea(vec4 sea, vec2 q, float h)
{
    return h > 0.0 ? max(h - seaAt(sea, q), 0.0) : 0.0;
}

// The most steps shownAt's search takes.
const int ShownSteps = 96;

// Which point of a hull heeled and trimmed shows at ship-local q, and the height its view's ray meets it at (under the
// point's own on a wall: a deck edge seen from the side): a point h over the waterline shows h times the sea's slope
// toward the low end and side, so the points that could show at q lie along q - h * slope, and the one that shows is
// the highest. The ray is walked down from the tallest column (sea.w) in steps of about stepM (a screen pixel or a
// height map texel, whichever is larger) across the map, then the edge it meets is narrowed down. Several can solve it
// where the slope is steep (the deck and the sea beside it, a bridge and the deck under it): taking any but the highest
// shows the ship twice. Only the steps whose point is on the height map are taken (off it, nothing stands, and h 0, the
// sea, always meets), on the same heights as the whole walk's: a steep hull's walk is mostly off the map.
vec2 shownAt(sampler2D heightTex, vec4 hmap, vec2 q, vec4 sea, float stepM, out float hit)
{
    hit = 0.0;
    float shift = sea.w * length(sea.yz);
    if (sea.w <= 0.5 || shift < 1e-4)
    {
        hit = shadowHeight(heightTex, hmap, q, 0.0);
        return q;
    }
    vec2 texel = 1.0 / (abs(hmap.xy) * vec2(textureSize(heightTex, 0)));
    int n = clamp(int(ceil(shift / max(stepM, min(texel.x, texel.y)))), 1, ShownSteps);
    float dh = sea.w / float(n);
    // the heights whose point q - h * slope is on the map (uv = p0 - h * d in [0, 1]), as the walk's steps, one wider
    vec2 p0 = q * hmap.xy + hmap.zw, d = sea.yz * hmap.xy;
    float ha = 0.0, hb = sea.w;
    for (int k = 0; k < 2; k++)
    {
        if (abs(d[k]) > 1e-9)
        {
            float a = (p0[k] - 1.0) / d[k], b = p0[k] / d[k];
            ha = max(ha, min(a, b));
            hb = min(hb, max(a, b));
        }
        else if (p0[k] < 0.0 || p0[k] > 1.0)
            hb = -1.0;
    }
    int first = hb < ha ? n : max(1, int(floor((sea.w - hb) / dh))), last = min(n - 1, int(ceil((sea.w - min(ha, sea.w)) / dh)));
    float lo = 0.0, hi = dh;   // lo meets the hull or the sea (h 0, step n, always does), hi is clear
    for (int i = first; i <= last; i++)
    {
        float h = sea.w - float(i) * dh;
        if (shadowHeight(heightTex, hmap, q - h * sea.yz, 0.0) >= h)
        {
            lo = h;
            hi = h + dh;
            break;
        }
    }
    for (int i = 0; i < 6; i++)
    {
        float h = 0.5 * (lo + hi);
        if (shadowHeight(heightTex, hmap, q - h * sea.yz, 0.0) >= h)
            lo = h;
        else
            hi = h;
    }
    hit = lo;
    return q - lo * sea.yz;
}

vec2 shownAt(sampler2D heightTex, vec4 hmap, vec2 q, vec4 sea, float stepM)
{
    float hit;
    return shownAt(heightTex, hmap, q, sea, stepM, hit);
}

// How much the hull shades a point q standing hp over the waterline: marching from it toward the light, a column
// standing higher than the light's ray, or something hanging that the ray meets, all over the sea's plane. march: x step, m; y steps; z softness, m; w the
// height map's mip level. Only the steps where the ray crosses the height map are taken (off it, nothing stands), and of
// those only the ones in cells it doesn't clear: ceilTex holds the most anything stands or hangs in cells of CeilCell of the
// map's texels a side, and of twice that a level up (Mips.Ceilings), so what's skipped could not have shaded it: the shade is
// the whole march's.
const int CeilCell = 8;
float hullShadow(sampler2D heightTex, sampler2D ceilTex, vec4 hmap, vec2 q, float hp, vec2 toLight, float tanEl, vec4 march, vec4 sea)
{
    float over = overSea(sea, q, hp);
    // the ray in the map's uv: in [0, 1] for t between enter and leave
    vec2 p0 = q * hmap.xy + hmap.zw, d = toLight * hmap.xy;
    vec2 inv = 1.0 / (abs(d) + 1e-9) * sign(d + 1e-12);
    vec2 ta = -p0 * inv, tb = (1.0 - p0) * inv;
    float enter = max(max(min(ta.x, tb.x), min(ta.y, tb.y)), 0.0);
    float leave = min(max(ta.x, tb.x), max(ta.y, tb.y));
    float shade = 0.0;
    int n = min(int(march.y), int(floor(leave / march.x)));
    int i = max(1, int(ceil(enter / march.x)));
    // the ray in the map's texels, and its height over the waterline, as the ceilings are; cells of a few steps at the least
    vec2 texels = vec2(textureSize(heightTex, 0)), from = p0 * texels, along = texels * d;
    float base = over + seaAt(sea, q), rise = tanEl + (sea.w > 0.5 ? dot(sea.yz, toLight) : 0.0);
    int top = textureQueryLevels(ceilTex) - 1, low = max(int(march.w + 0.5) - 1, 0), level = top;
    while (i <= n && shade < 1.0)
    {
        int last = n;
        if (low <= top)
        {
            float cell = float(CeilCell << level), t = float(i) * march.x;
            vec2 c = floor((from + along * t) / cell);
            vec2 out_ = ((c + step(0.0, along)) * cell - from) / (abs(along) + 1e-9) * sign(along + 1e-12);   // where it leaves the cell
            last = clamp(int(floor(min(out_.x, out_.y) / march.x)), i, n);
            float ray = base + min(t * rise, float(last) * march.x * rise);   // its lowest on the way
            if (texelFetch(ceilTex, clamp(ivec2(c), ivec2(0), textureSize(ceilTex, level) - 1), level).r * 63.75 <= ray)
            {
                i = last + 1;   // clear of all of it
                level = min(level + 1, top);
                continue;
            }
            if (level > low)
            {
                level--;
                continue;
            }
        }
        for (; i <= last && shade < 1.0; i++)
        {
            float t = float(i) * march.x;
            vec2 at = q + toLight * t;
            float occ = overSea(sea, at, shadowHeight(heightTex, hmap, at, march.w));
            float ray = over + t * tanEl;
            shade = max(shade, clamp((occ - ray) / march.z, 0.0, 1.0));
            float hang = overSea(sea, at, hangHeight(heightTex, hmap, at, march.w));
            if (hang > 0.0)
            {
                float foot = hang - max(HangThick, march.x * tanEl);
                float met = min(clamp((hang - ray) / march.z, 0.0, 1.0), clamp((ray - foot) / march.z + 1.0, 0.0, 1.0));
                shade = max(shade, met * HangWide / (HangWide + 0.0093 * t * sqrt(1.0 + tanEl * tanEl)));
            }
        }
    }
    return shade;
}

float hullShadow(sampler2D heightTex, sampler2D ceilTex, vec4 hmap, vec2 q, float hp, vec2 toLight, float tanEl, vec4 march)
{
    return hullShadow(heightTex, ceilTex, hmap, q, hp, toLight, tanEl, march, vec4(0.0));
}

// A point in a turret's uv: frame xy its uv (0, 0) corner, zw its u edge, both ship metres (the v edge is u turned
// +90°, as the turrets' quads are made).
vec2 turretUv(vec2 q, vec4 frame)
{
    vec2 d = q - frame.xy, u = frame.zw;
    return vec2(dot(d, u), dot(d, vec2(-u.y, u.x))) / dot(u, u);
}

// The most steps a ray takes through a turret, and how far what is on its roof stands over it, m (the quads allow for it).
const int TurretSteps = 128;
const float RoofGear = 1.8;
// A turret's own height map holds metres over its foot in steps of 1/16 (HeightMap.TurretStepM).
const float TurretScale = 15.9375;

// How much a turret shades a receiver at q standing h over the waterline: the ray from it toward the light, followed through
// the turret from its foot (its roof less its height, tall) to over its roof, against its own height map in its own frame
// (red the house, a column up from its foot; green what hangs clear of the deck: its barrels). lod: the map's mip level.
float turretShadow(sampler2D ownTex, vec2 q, float h, float roof, float tall, vec2 toLight, float tanEl, vec4 frame, float lod, float soft)
{
    float foot = roof - tall, enter = max((foot - h) / tanEl, 0.0), leave = (roof + RoofGear - h) / tanEl;
    if (leave <= enter)
        return 0.0;
    ivec2 size = textureSize(ownTex, 0);
    float texel = length(frame.zw) / float(size.x) * exp2(lod), stepM = max(max(texel, 0.1), (leave - enter) / float(TurretSteps));
    int k = clamp(int(lod + 0.5), 0, textureQueryLevels(ownTex) - 1), n = int(ceil((leave - enter) / stepM));
    ivec2 at = textureSize(ownTex, k);
    // the ray in the turret's uv: a point and what a metre along adds
    vec2 p0 = turretUv(q, frame), d = turretUv(q + toLight, frame) - p0;
    float shade = 0.0;
    for (int i = 0; i <= n && shade < 1.0; i++)
    {
        float t = enter + float(i) * stepM, z = h + t * tanEl - foot;
        vec2 uv = p0 + d * t;
        if (any(lessThan(uv, vec2(0.0))) || any(greaterThanEqual(uv, vec2(1.0))))
            continue;
        shade = max(shade, clamp((textureLod(ownTex, uv, lod).r * TurretScale - z) / soft, 0.0, 1.0));
        float hang = texelFetch(ownTex, ivec2(uv * vec2(at)), k).g * TurretScale;
        if (hang > 0.0)   // a barrel, with the softness about a third as thick as its house is tall
            shade = max(shade, min(clamp((hang - z) / soft, 0.0, 1.0), clamp((z - hang + max(0.26 * tall, stepM * tanEl)) / soft + 1.0, 0.0, 1.0)));
    }
    return shade;
}

// The mip level a turret's own height map is read at, by the pixel's size.
float turretLod(sampler2D ownTex, vec2 uv)
{
    vec2 px = fwidth(uv) * vec2(textureSize(ownTex, 0));
    return clamp(log2(max(max(px.x, px.y), 1.0)), 0.0, float(textureQueryLevels(ownTex) - 1));
}

// How high what shows at a turret's uv stands over its foot, m: a barrel, or the house.
float turretHeight(sampler2D ownTex, vec2 uv)
{
    float lod = turretLod(ownTex, uv);
    int k = int(lod + 0.5);
    float hang = texelFetch(ownTex, clamp(ivec2(uv * vec2(textureSize(ownTex, k))), ivec2(0), textureSize(ownTex, k) - 1), k).g * TurretScale;
    return hang > 0.0 ? hang : textureLod(ownTex, uv, lod).r * TurretScale;
}

// How much a turret shades itself at its own uv (its hoods and cupolas its roof, its house its barrels): the ray toward the light,
// dir its uv a metre along, through its own height map; the steps lengthen, so a low sun's long shadows take no more of them.
float turretSelfShadow(sampler2D ownTex, vec2 uv, vec2 dir, float tanEl)
{
    vec2 size = vec2(textureSize(ownTex, 0));
    float lod = turretLod(ownTex, uv), from = turretHeight(ownTex, uv);
    float stepM = max(0.1, exp2(lod) / max(length(dir * size), 1e-6)), shade = 0.0;   // a texel, metres
    for (int i = 1; i <= 32 && shade < 1.0; i++)
    {
        float t = stepM * float(i) * (1.0 + 0.04 * float(i));
        vec2 at = uv + dir * t;
        if (any(lessThan(at, vec2(0.0))) || any(greaterThanEqual(at, vec2(1.0))))
            break;
        shade = max(shade, clamp((textureLod(ownTex, at, lod).r * TurretScale - from - t * tanEl) / 0.15, 0.0, 1.0));
    }
    return shade;
}

// A turret's shadow's alpha over what the hull's shadow (hs) already darkens there, so the two come out as the darker
// of them rather than their product: both by the shadow's opacity.
float shadowOver(float turret, float hs, float opacity)
{
    return opacity * (max(turret, hs) - hs) / max(1.0 - opacity * hs, 1e-3);
}
