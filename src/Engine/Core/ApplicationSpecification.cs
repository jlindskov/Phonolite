using Phonolite.Platform;

namespace Phonolite.Core;

public sealed record ApplicationSpecification
{
    public required string Name { get; init; }
    public required WindowSpecification WindowSpecification { get; init; }

    /// <summary>
    /// Loads RenderDoc at startup so F12 captures a frame. Off by default: its hooks slow rendering down and can
    /// interfere with the validation layers.
    /// </summary>
    public bool EnableFrameCapture { get; init; }
}
