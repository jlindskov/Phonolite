namespace Phonolite.Audio;

public interface IAudioDevice : IDisposable
{
    string DeviceName { get; }
    
    SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate, string name);
    
    void Play(SoundHandle sound);
    
}