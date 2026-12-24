using Brutal.Numerics;

namespace Phonolite.Rendering;

/// <summary>
/// A loaded model, from ModelLoader.Load: a list of parts to draw. Load it once and draw it as often as you like. The
/// renderer owns the meshes, textures and materials, so there's nothing to dispose.
/// </summary>
public sealed class Model
{
    private readonly ModelPart[] _parts;

    internal Model(ModelPart[] parts) => _parts = parts;

    /// <summary>A span, so looping over it every frame doesn't allocate.</summary>
    public ReadOnlySpan<ModelPart> Parts => _parts;
}

public static class ModelExtensions
{
    /// <summary>Draws every part of the model, placed in the world by <paramref name="modelMatrix"/>.</summary>
    public static void DrawModel(this IRenderContext context, Model model, float4x4 modelMatrix)
    {
        // First the part's place inside the model, then the model's place in the world.
        foreach (var part in model.Parts)
            context.DrawMesh(part.Mesh, part.Transform * modelMatrix, part.Material);
    }
}

/// <summary>One thing to draw.</summary>
/// <param name="Mesh">Its shape. Several parts can share one.</param>
/// <param name="Material">How its surface looks, from the file.</param>
/// <param name="Transform">Places the part inside the model. DrawModel adds the model's place in the world.</param>
public readonly record struct ModelPart(MeshHandle Mesh, MaterialHandle Material, float4x4 Transform);
