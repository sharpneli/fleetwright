#version 450
// The ships' clearings in the smoke (docs/visuals/hits-and-fires.md V2, SmokeFieldRenderer): a soft capsule over each ship
// drawn as herself, into a small mask the field's resolve thins its smoke by. A quad a ship, 6 vertices from gl_VertexIndex.
struct Hull
{
    vec4 at;     // xyz: her middle, m from the eye; w: half her length, m
    vec4 axis;   // xyz: toward her bow, unit; w: half her beam, m
};

layout(std430, set = 0, binding = 0) readonly buffer Hulls { Hull hulls[]; };

layout(set = 1, binding = 0) uniform View
{
    vec4 right;   // xyz: the camera's right; w: tan of half the horizontal field
    vec4 up;      // xyz: the camera's up; w: tan of half the vertical field
    vec4 fwd;     // xyz: the camera's forward; w: how far the clearing's edge fades out from the hull, m
};

layout(location = 0) out vec2 fragLoc;
layout(location = 1) flat out vec3 fragHull;   // half her length and beam, the edge, m

void main()
{
    Hull h = hulls[gl_InstanceIndex];
    vec2 corners[6] = vec2[](vec2(-1, -1), vec2(1, -1), vec2(1, 1), vec2(-1, -1), vec2(1, 1), vec2(-1, 1));
    fragLoc = corners[gl_VertexIndex] * (vec2(h.at.w, h.axis.w) + fwd.w);
    fragHull = vec3(h.at.w, h.axis.w, fwd.w);
    vec3 r = h.at.xyz + h.axis.xyz * fragLoc.x + normalize(cross(fwd.xyz, h.axis.xyz)) * fragLoc.y;
    float d = dot(r, fwd.xyz);
    gl_Position = vec4(dot(r, right.xyz) / right.w, dot(r, up.xyz) / up.w, 0.5 * d, d);
}
