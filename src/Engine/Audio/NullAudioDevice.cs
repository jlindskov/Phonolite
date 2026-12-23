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

    public void Stop(VoiceHandle voice) { }
    public void SetVolume(VoiceHandle voice, float volume) { }
    public void SetLooping(VoiceHandle voice, bool loop) { }
    public bool IsPlaying(VoiceHandle voice) => false;

    public void Dispose() { }
}
