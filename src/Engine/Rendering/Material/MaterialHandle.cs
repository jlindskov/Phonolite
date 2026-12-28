namespace Phonolite.Rendering;

/// <summary>
/// Game code's reference to a material, from IRenderer.CreateMaterial. The default handle (Id 0) is fine to draw with:
/// it's the default material, which shows the checkerboard.
/// </summary>
public readonly record struct MaterialHandle(int Id);