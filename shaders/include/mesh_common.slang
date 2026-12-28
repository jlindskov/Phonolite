// What the shaders that show a mesh share: the vertex shader, and the material's colour.
// Not compiled on its own: lit.slang and unlit.slang include it.
//
// Draws a mesh whose vertices are read through a GPU pointer (vertex pulling, as in Crest).
// No vertex buffers are bound: the push constants carry the vertex buffer's address, and the shader
// indexes it with SV_VertexID. With an indexed draw, SV_VertexID is the value read from the index buffer.

#include "mesh_data.slang"

struct VSOutput
{
    float4 position : SV_Position;
    float3 worldPosition : WORLDPOS;
    float3 normal   : NORMAL;   // in world space
    float3 color    : COLOR;
    float2 uv       : UV;
    float4 tangent  : TANGENT;  // xyz in world space, w = the vertex's sign, flipped on mirrored shapes
};

// -1 when the matrix mirrors the shape (e.g. a scale of -1 on one axis), otherwise 1. (The sign of its determinant.)
// Cross products follow the right-hand rule, and in a mirror a right hand becomes a left one: they come out backwards.
float getMirrorSign(float3x3 model)
{
    return sign(dot(model[0], cross(model[1], model[2])));
}

// Turns a normal from the mesh's space to world space. Multiplying by the model matrix would squash the normal along
// with the shape, but on a flattened shape it has to point more upwards, not less. A normal only has to stay at a right
// angle to the surface, and that's what a cross product gives. The length isn't 1 afterwards: lit.slang fixes that.
// (This is the inverse transpose of the matrix, times a number.)
float3 transformNormal(float3x3 model, float3 normal)
{
    float3x3 normalMatrix = float3x3(
        cross(model[1], model[2]),
        cross(model[2], model[0]),
        cross(model[0], model[1]));

    // On a mirrored shape the normal would point inwards, so flip it.
    return mul(normalMatrix, normal) * getMirrorSign(model);
}

[shader("vertex")]
VSOutput vertexMain(uint vertexIndex : SV_VertexID)
{
    Vertex v = pc.vertices[vertexIndex];

    VSOutput output;
    float4 worldPosition = mul(pc.model, float4(v.position, 1.0));
    output.position = mul(pc.scene.viewProjection, worldPosition);
    output.worldPosition = worldPosition.xyz;
    output.normal   = transformNormal((float3x3)pc.model, v.normal);   // float3x3: a direction has no position
    output.color    = v.color;
    output.uv       = v.uv; 
    // Not transformNormal: a tangent lies in the surface, so it stretches along with the shape like any edge of it.
    // The sign corrects the cross product that lit.slang makes the bitangent with.
    output.tangent  = float4(mul((float3x3)pc.model, v.tangent.xyz), v.tangent.w * getMirrorSign((float3x3)pc.model));
    
    return output;
}

// The surface's own colour, before any light.
float3 getBaseColor(Material material, VSOutput input)
{
    return material.baseColor.rgb * textures[material.textureIndex].Sample(input.uv).rgb * input.color;
}
