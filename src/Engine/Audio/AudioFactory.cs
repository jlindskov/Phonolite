using Phonolite.Audio.OpenAl;

namespace Phonolite.Audio;

/// <summary>The one place that picks the audio backend, like RendererFactory does for the renderer.</summary>
public static class AudioFactory
{
    /// <summary>Never fails because of a missing audio device: then the game runs silently.</summary>
    public static IAudioDevice Create()
    {
        // "??" means: if the left side is null, use the right side.
        return OpenAlAudioDevice.TryCreate() ?? (IAudioDevice)new NullAudioDevice();
    }
}
