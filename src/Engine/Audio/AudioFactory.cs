using Phonolite.Audio.OpenAl;

namespace Phonolite.Audio;

/// <summary>The one place that picks the audio backend, like RendererFactory does for the renderer.</summary>
public static class AudioFactory
{
    public static IAudioDevice Create() => new OpenAlAudioDevice();
}
