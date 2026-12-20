using Phonolite.Platform;

namespace Phonolite.Core;

public sealed record ApplicationSpecification
{
    public required string Name { get; init; }
    public required WindowSpecification WindowSpecification { get; init; }
}
