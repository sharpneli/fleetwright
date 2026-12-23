// Wear (docs/visuals/sprite-rework.md, "Wear"): the bake stores where dirt and rust show on a class's paint, in its
// material layer's last two channels, and the ship shaders scale it by each ship's own wear, 0 (fresh from the yard) to
// 1 (the end of a long war), so ships of a class differ and one can age with no new bake.

// dirt: the share of the light it takes at the default wear (0.6), below 0 where paint and wood have bleached
const float WearDirtLow = -0.25, WearDirtRange = 0.9;

float wearDirt(float d) { return clamp((d - WearDirtLow) / WearDirtRange, 0.0, 1.0); }

// rust that breaks out at wear `at`: 0 for never
float wearRust(float at) { return clamp((1.2 - at) / 1.2, 0.0, 1.0); }

// a sprite's pixel at a ship's wear: its albedo (sRGB-coded) and roughness, from the material texel's stored marks
// (dirt, rust: not premultiplied)
void applyWear(inout vec3 rgb, inout float roughness, vec2 marks, float wear)
{
    float w = wear / 0.6 * (0.85 + 0.42 * wear * wear);   // 1 at the default, about 2.1 at the end
    float d = (marks.x * WearDirtRange + WearDirtLow) * w;
    // sqrt: the light's share, near enough, on a coded value
    rgb *= sqrt(clamp(1.0 - d, 0.12, 1.4));
    float r = clamp((wear - 1.2 * (1.0 - marks.y)) / 0.3, 0.0, 1.0) * 0.75;
    rgb = mix(rgb, vec3(0.40, 0.23, 0.13), r);
    roughness = clamp(roughness + 0.25 * max(d, 0.0) + 0.3 * r, 0.0, 1.0);
}
