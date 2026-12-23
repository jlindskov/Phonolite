namespace Phonolite.Audio;

/// <summary>
/// The engine's view of the sound card. A sound is loaded audio (Unity's AudioClip), a voice is one playing copy of it
/// (Unity's AudioSource). No OpenAL types appear here. Call it from the main thread only.
/// </summary>
public interface IAudioDevice : IDisposable
{
    string DeviceName { get; }

    /// <summary>How many sounds can play at once.</summary>
    int VoiceCount { get; }

    /// <summary>How many voices are in use right now. Asks every voice, so it's meant for debug UI.</summary>
    int VoicesInUse { get; }
    
    SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate, string name);
    
    /// <summary>
    /// Starts a sound on a free voice, or takes over the oldest one if all are busy. Ignore the result for one-shots;
    /// keep it to change or stop the sound later.
    /// </summary>
    /// <param name="sound">From CreateSound or SoundLoader. The default handle plays nothing.</param>
    /// <param name="volume">0 is silent, 1 is unchanged, 0.5 is about -6 dB.</param>
    /// <param name="loop">Repeat until stopped.</param>
    VoiceHandle Play(SoundHandle sound, float volume = 1f, bool loop = false);

    // These do nothing if the sound has already ended.

    void Stop(VoiceHandle voice);
    void SetVolume(VoiceHandle voice, float volume);

    /// <summary>Turning looping off lets the sound play to its end, then it stops.</summary>
    void SetLooping(VoiceHandle voice, bool loop);

    bool IsPlaying(VoiceHandle voice);
}
