// Shows the material's own colour, whatever the light. It still goes through the tonemap pass, so it's how much light the
// surface gives off: 1 ends up less than white. For grids, debug lines and glowing signs.

#include "include/mesh_common.slang"

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    Material material = pc.materials[pc.materialIndex];
    return float4(getBaseColor(material, input), 1.0);
}
