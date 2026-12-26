using Brutal.Numerics;

namespace Phonolite.Audio;

/// <summary>
/// Stands in when the computer has no audio device, so the game runs silently and never has to check whether audio
/// exists. Every handle it gives out is empty, and does nothing.
/// </summary>
internal sealed class NullAudioDevice : IAudioDevice
{
    public string DeviceName => "None";
    public int VoiceCount => 0;
    public int VoicesInUse => 0;

    public SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate, string name) => default;
    public VoiceHandle Play(SoundHandle sound, float volume = 1f, bool loop = false) => default;
    public VoiceHandle Play(SoundHandle sound, float3 position, SoundSettings settings, float volume = 1f, bool loop = false) => default;
    public void SetListener(float3 position, float3 forward, float3 up) { }

    public void Stop(VoiceHandle voice) { }
    public void SetVolume(VoiceHandle voice, float volume) { }
    public void SetPosition(VoiceHandle voice, float3 position) { }
    public void SetSettings(VoiceHandle voice, SoundSettings settings) { }
    public void SetLooping(VoiceHandle voice, bool loop) { }
    public bool IsPlaying(VoiceHandle voice) => false;
    public SoundState GetState(VoiceHandle voice)
    {
        return SoundState.Stopped; 
    }

    public void Dispose() { }
}
