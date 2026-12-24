using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// A loaded model, from ModelLoader.Load: a list of parts to draw. Load it once and draw it as often as you like. The
/// renderer owns the meshes and materials, so there's nothing to dispose.
/// </summary>
public sealed class Model
{
    private readonly ModelPart[] _parts;

    internal Model(ModelPart[] parts) => _parts = parts;

    /// <summary>A span, so looping over it every frame doesn't allocate.</summary>
    public ReadOnlySpan<ModelPart> Parts => _parts;
}

/// <summary>One thing to draw.</summary>
/// <param name="Mesh">Its shape. Several parts can share one.</param>
/// <param name="Material">How its surface looks, from the file.</param>
/// <param name="Transform">Places the part inside the model. To place the model in the world too, draw with
/// part.Transform * modelMatrix.</param>
public readonly record struct ModelPart(MeshHandle Mesh, MaterialHandle Material, float4x4 Transform);
