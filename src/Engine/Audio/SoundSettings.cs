namespace Phonolite.Audio;

/// <summary>
/// How a sound with a position behaves: how it gets quieter with distance, and how big it is. Use "new SoundSettings()",
/// never "default", or the distances are 0.
/// </summary>
public struct SoundSettings
{
    /// <summary>Full volume up to here. Beyond it, about 6 dB quieter each time the distance doubles.</summary>
    public float MinDistance = 1f;

    /// <summary>From here on it doesn't get any quieter. It isn't silent there.</summary>
    public float MaxDistance = 50f;

    /// <summary>
    /// How big the sound is. 0 is a point. A bigger one spreads out as you get closer, and is all around you inside it.
    /// </summary>
    public float Radius = 0f;

    public SoundSettings() { }
}
