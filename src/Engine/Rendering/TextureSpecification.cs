namespace Phonolite.Rendering;

/// <summary>How pixels are blended when a texture is drawn larger or smaller than it is.</summary>
public enum TextureFilter
{
    Linear,    // smooth
    Nearest,   // hard pixels, for pixel art
}

/// <summary>What a texture shows outside the 0 to 1 UV range.</summary>
public enum TextureWrapMode
{
    Repeat,
    Clamp,    // the edge pixels continue
    Mirror,   // repeats, flipped every other time
}

/// <summary>How the numbers in a texture are stored.</summary>
public enum TextureColorSpace
{
    Srgb,     // colours: converted to linear light when read
    Linear,   // roughness, metallic, normals: read exactly as stored
}

/// <summary>
/// How a texture is read (Unity's Filter Mode, Wrap Mode and sRGB checkbox). The default is Linear, Repeat and Srgb,
/// because those are the first (0) values of their enums.
/// </summary>
public readonly record struct TextureSpecification
{
    public TextureFilter Filter { get; init; }
    public TextureWrapMode WrapMode { get; init; }
    public TextureColorSpace ColorSpace { get; init; }
}
