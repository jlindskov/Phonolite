using Brutal.Numerics;

namespace Phonolite.Rendering;

internal readonly record struct DrawCommand(MeshHandle Mesh, float4x4 Model, MaterialHandle Material);