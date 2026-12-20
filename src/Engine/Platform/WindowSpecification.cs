namespace Phonolite.Platform;

public sealed record WindowSpecification
{
    public required string Title { get; init; }
    public int Width { get; init; } = 1600;
    public int Height { get; init; } = 800;
    public bool Resizable { get; init; } = false;
}
