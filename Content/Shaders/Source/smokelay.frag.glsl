#version 450
// The smoke field, lit at half the size (smokeresolve.frag, SmokeFieldRenderer), laid over the scene: premultiplied, one tap.
layout(location = 0) in vec2 fragUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform sampler2D lit;

void main()
{
    outColor = textureLod(lit, fragUv, 0.0);
    if (outColor.a < 0.002)
        discard;
}
