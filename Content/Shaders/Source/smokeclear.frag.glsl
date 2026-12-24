#version 450
// A ship's clearing in the smoke (smokeclear.vert): whole over the hull, gone the edge's width off it.
layout(location = 0) in vec2 fragLoc;
layout(location = 1) flat in vec3 fragHull;

layout(location = 0) out vec4 outClear;

void main()
{
    float along = max(abs(fragLoc.x) - (fragHull.x - fragHull.y), 0.0);
    float d = length(vec2(along, fragLoc.y)) - fragHull.y;
    outClear = vec4(1.0 - smoothstep(0.0, fragHull.z, d));
}
