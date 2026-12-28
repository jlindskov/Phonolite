namespace Phonolite.Rendering;

/// <summary>
/// Shows one input of the lighting as colours instead of the finished picture, for IRenderContext.BeginScene. Red is
/// X (right), green is Y (up) and blue is Z (towards the starting camera): more colour points that way, less points the
/// opposite way. The numbers are also in lit.slang.
/// </summary>
public enum DebugView
{
    None = 0,
    Normals = 1,
    Tangents = 2,

    /// <summary>The shadow map, laid over the scene. Lighter is closer to the sun, and red is outside the map.</summary>
    ShadowMap = 3,
}
