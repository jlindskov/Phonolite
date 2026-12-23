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

/// <summary>
/// How a texture is read (Unity's Filter Mode and Wrap Mode). The default is Linear and Repeat, because those are the
/// first (0) values of their enums.
/// </summary>
public readonly record struct TextureSpecification
{
    public TextureFilter Filter { get; init; }
    public TextureWrapMode WrapMode { get; init; }
}
