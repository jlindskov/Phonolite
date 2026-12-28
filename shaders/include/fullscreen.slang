// One triangle that covers everything a pass draws into: Draw(3), with no vertex or index buffer.

struct VSOutput
{
    float4 position : SV_Position;
    float2 uv       : TEXCOORD0;   // (0, 0) in the top-left corner, (1, 1) in the bottom-right
};

// The corners are (-1, -1), (3, -1) and (-1, 3). The screen goes from -1 to 1, so it fits inside, and the GPU cuts off
// the rest. Two triangles would also work, but then the pixels along the diagonal are partly drawn twice.
[shader("vertex")]
VSOutput vertexMain(uint vertexIndex : SV_VertexID)
{
    float2 corner = float2((vertexIndex << 1) & 2, vertexIndex & 2);   // (0, 0), (2, 0), (0, 2)

    VSOutput output;
    output.position = float4(corner * 2.0 - 1.0, 0.0, 1.0);
    output.uv = corner;
    return output;
}
