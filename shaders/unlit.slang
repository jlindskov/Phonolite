// Shows the material's exact colour: no light and no tonemapping. For grids, debug lines and glowing signs.

#include "include/mesh_common.slang"

[shader("fragment")]
float4 fragmentMain(VSOutput input) : SV_Target
{
    Material material = pc.materials[pc.materialIndex];
    return float4(getBaseColor(material, input), 1.0);
}
