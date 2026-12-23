#version 450
// The ship card's view from above as a black and white aerial photograph (AerialPhoto.cs): the lit sprite over a sea
// made here, in ship metres, with the wake of a ship under way; then the film: orthochromatic (blue light, dark reds),
// a soft lens, its curve, grain, dust and fiducial marks. A still: nothing in it moves.
layout(location = 0) in vec2 fragUv;

layout(set = 2, binding = 0) uniform sampler2D shipTex;   // the ship and her shadow, premultiplied, clear where the sea is

layout(set = 3, binding = 0) uniform Params
{
    vec4 frame;   // xy: the picture in pixels, z: pixels a metre, w: the ship's own seed, 0-1
    vec4 ship;    // x: length, y: beam, m; z: the size of a grain, pixels; w: how hard she steams, 0-1
    vec4 sun;     // xy: toward it, ship-local
};

layout(location = 0) out vec4 outColour;

float hash(vec2 p)
{
    vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float fbm(vec2 p)
{
    float s = 0.0, a = 0.5;
    for (int i = 0; i < 4; i++, a *= 0.5)
    {
        s += a * noise(p);
        p = mat2(1.62, 1.18, -1.18, 1.62) * p + 17.3;
    }
    return s;
}

// the sea's surface: a low swell and the wind's chop over it, crests short and broken
float waves(vec2 p)
{
    vec2 w = mat2(0.86, 0.51, -0.51, 0.86) * p;
    vec2 bend = 2.2 * vec2(noise(w * 0.09), noise(w * 0.09 + 40.0));
    float h = 0.50 * fbm(vec2(w.x * 0.055, w.y * 0.022) + 0.15 * bend);
    h += 0.24 * fbm(vec2(w.x * 0.36, w.y * 0.21) + bend);
    return h + 0.15 * fbm(w * vec2(1.05, 0.80) + bend);
}

float shipAt(vec2 uv) { return smoothstep(0.88, 0.99, texture(shipTex, uv).a); }

// how much foam lies at a point: along her sides, off her bow, and churned up astern
float foam(vec2 p, vec2 uv)
{
    float L = ship.x, B = ship.y, seed = frame.w * 91.0;
    vec2 m = frame.z / frame.xy;   // uv a metre
    float near = 0.0;
    for (int i = 0; i < 8; i++)
    {
        float a = float(i) * 0.7854;
        vec2 d = vec2(cos(a), sin(a));
        near += shipAt(uv + d * 0.9 * m) + 0.5 * shipAt(uv + d * 2.2 * m);
    }
    float lace = fbm(p * vec2(0.45, 0.9) + seed), fine = fbm(p * vec2(1.4, 2.4) + seed);
    float f = smoothstep(0.0, 5.0, near) * smoothstep(0.30, 0.62, 0.5 * lace + 0.5 * fine) * 0.9;
    float y = abs(p.y), aft = 0.5 * L - p.x;   // metres abaft the stem
    if (aft > 0.0)   // the bow wave's arm, breaking, then only a ridge
    {
        float arm = 0.46 * B * (1.0 - exp(-aft / (0.16 * L))) + 0.13 * aft + 0.4, off = y - arm - 1.6 * (noise(vec2(p.x * 0.12, p.y > 0.0 ? 3.0 : 9.0) + seed) - 0.5);
        float wide = 0.7 + 0.022 * aft;
        float crest = exp(-off * off / (wide * wide)) + 0.45 * smoothstep(0.0, 1.0, -off / (4.0 * wide)) * smoothstep(-7.0 * wide, -4.0 * wide, off);
        f += crest * exp(-aft / (0.42 * L)) * smoothstep(0.26, 0.60, fine * 0.6 + lace * 0.4) * 1.25;
    }
    float astern = -0.5 * L + 0.02 * L - p.x + 5.0 * (noise(vec2(p.y * 0.35, seed)) - 0.5);
    if (astern > 0.0)   // the screws' wash
    {
        float w = 0.36 * B * (1.0 + 0.9 * smoothstep(0.0, 0.5 * L, astern)), e = y / w;
        float wash = smoothstep(1.15, 0.75, e + 0.35 * (lace - 0.5));
        float edge = exp(-pow((e - 0.85) / 0.22, 2.0));
        f += (wash * smoothstep(0.32, 0.68, fine * 0.55 + lace * 0.45) * 0.80 + 0.50 * edge * lace) * exp(-astern / (0.30 * L)) * smoothstep(-1.0, 7.0, astern);
    }
    return clamp(f * ship.w, 0.0, 1.0);
}

float film(vec3 c) { return dot(c, vec3(0.16, 0.50, 0.34)); }

float scene(vec2 uv)
{
    vec2 p = (uv - 0.5) * frame.xy / frame.z;
    const float e = 0.6;
    vec2 sp = p + frame.w * 700.0;
    float h = waves(sp);
    float lit = (waves(sp + sun.xy * e) - h) / e;   // slopes turned to the sun are the lighter
    float sea = 0.165 - 0.42 * lit + 0.10 * (h - 0.42) + 0.07 * (fbm(sp * 0.010) - 0.5);
    sea += 0.30 * smoothstep(0.30, 0.62, -lit) * noise(sp * 0.8);   // glints where a face looks at the sun
    sea = mix(sea, 0.74 + 0.25 * (h - 0.42), foam(p, uv));
    vec4 s = texture(shipTex, uv);
    return pow(film(s.rgb), 1.18) * 1.42 + sea * (1.0 - s.a);
}

void main()
{
    vec2 px = 1.0 / frame.xy;
    vec2 c = fragUv * 2.0 - 1.0;
    // the lens: a little soft, more toward the corners
    float r = 0.45 + 0.55 * dot(c, c) * 0.5;
    float v = 0.40 * scene(fragUv);
    v += 0.15 * (scene(fragUv + vec2(r, 0) * px) + scene(fragUv - vec2(r, 0) * px) + scene(fragUv + vec2(0, r) * px) + scene(fragUv - vec2(0, r) * px));
    v *= 1.0 - 0.20 * smoothstep(0.35, 1.9, dot(c, c));   // it falls off to the corners
    // the film's curve: deep but open shadows, whites that hold
    v = clamp(v, 0.0, 1.2);
    v = mix(v, v * v * (3.0 - 2.0 * min(v, 1.0)), 0.55);
    v = 0.045 + 0.89 * (1.0 - exp(-1.75 * v)) / (1.0 - exp(-1.75));
    // grain, clumped, heaviest in the middle tones
    vec2 g = fragUv * frame.xy / ship.z;
    float grain = (noise(g + 31.0) + noise(g * 1.9 + 7.0) + hash(floor(g * 2.0)) - 1.5) * 0.085;
    v += grain * (0.35 + 1.1 * v * (1.0 - v) * 2.0);
    // what the darkroom left: specks of dust, a hair, a scratch along the film
    vec2 cell = floor(fragUv * frame.xy / 90.0), in_ = fract(fragUv * frame.xy / 90.0);
    float pick = hash(cell + frame.w * 50.0);
    vec2 at = vec2(hash(cell + 3.1), hash(cell + 8.7));
    if (pick > 0.93)
        v = mix(v, 0.93, 0.7 * smoothstep(0.013 * ship.z * (0.5 + pick), 0.0, length(in_ - at)));
    float line = fragUv.y - (0.18 + 0.6 * frame.w) - 0.004 * sin(fragUv.x * 5.0);
    v += 0.05 * smoothstep(1.1 * px.y, 0.0, abs(line)) * step(0.35, noise(vec2(fragUv.x * 14.0, 2.0)));
    // the camera's fiducial marks, burnt into the middle of each side
    vec2 q = (0.5 - abs(fragUv - 0.5)) * frame.xy / ship.z, mid = abs(fragUv - 0.5) * frame.xy / ship.z;
    if (mid.x < 5.0 - 0.7 * q.y || mid.y < 5.0 - 0.7 * q.x)
        v = 0.95;
    vec3 tone = mix(vec3(0.055, 0.050, 0.047), vec3(0.955, 0.945, 0.915), clamp(v, 0.0, 1.0));   // a warm silver print
    outColour = vec4(tone, 1.0);
}
