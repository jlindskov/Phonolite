using System.Diagnostics;
using System.Runtime.InteropServices;
using Phonolite.Core;

namespace Phonolite.Audio.OpenAl;

using Brutal.OpenAlApi;

internal sealed class OpenAlAudioDevice : IAudioDevice
{
    private struct Voice()
    {
        public AlSource Source = Al.GenSource();
        public ulong PlayingId = 0; 
    }
    
    public string DeviceName { get; }
    public int VoiceCount => _voices.Length;

    public int VoicesInUse
    {
        get
        {
            int count = 0;
            foreach (var voice in _voices)
            {
                if (IsInUse(voice.Source))
                    count++;
            }
            return count;
        }
    }

    private readonly Device _device;
    private readonly Context _context;
    private readonly List<AlBuffer> _buffers = new List<AlBuffer>();

    private ulong _playingId = 0;
    
    private readonly Voice[] _voices;

    /// <summary>Null if there is no audio device to open. Any other problem is a bug, and still throws.</summary>
    public static OpenAlAudioDevice? TryCreate()
    {
        Device device;
        try
        {
            device = Alc.OpenDevice();
        }
        catch (AlcException e)
        {
            Log.Core.Warning($"No audio device could be opened ({e.Message}). Running without sound.");
            return null;
        }

        return new OpenAlAudioDevice(device);
    }

    private OpenAlAudioDevice(Device device)
    {
        _device = device;

        try
        {
            _context = _device.CreateContext();
            _context.MakeCurrent();
            DeviceName = _device.AllDevicesSpecifier ?? "UnknownDevice";
            _voices = new Voice[32];
            
            for (int i = 0; i < _voices.Length; i++)
                _voices[i] = new Voice();
            
            Al.ThrowIfError();
        }
        catch
        {
            // Dispose never runs for an object whose constructor threw, so close what was opened here.
            Context.MakeCurrent(null);
            _context?.Dispose();
            _device.Dispose();
            throw;
        }

        Log.Core.Info($"Created Audio Device: {DeviceName}");
    }

    public SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate, string name)
    {
        Debug.Assert(channels > 0);
        Debug.Assert(channels <= 2);
        var buffer = Al.GenBuffer();

        AlFormat format = channels == 2 ? AlFormat.StereoFloat32 : AlFormat.MonoFloat32;
        buffer.SetData(format, MemoryMarshal.AsBytes(samples), sampleRate); 
        int id = _buffers.Count + 1; 
        _buffers.Add(buffer);
        Al.ThrowIfError();

        float seconds = (float)samples.Length / channels / sampleRate;
        Log.Core.Trace($"Loaded sound '{name}' ({seconds:F1} s, {sampleRate} Hz, {(channels == 2 ? "stereo" : "mono")})");
        return new SoundHandle(id);
    }

    public VoiceHandle Play(SoundHandle sound, float volume = 1f, bool loop = false)
    {
        if (!sound.IsValid) return default;

        int index = FindFreeVoice();
        ref var voice = ref _voices[index];

        voice.Source.Stop();
        voice.Source.Buffer = _buffers[sound.Id - 1];
        // A voice keeps its settings from the last sound, so set all of them every time.
        voice.Source.Gain = Math.Clamp(volume, 0f, 1f);
        voice.Source.Looping = loop;
        voice.Source.Play();
        voice.PlayingId = ++_playingId;

        Al.ThrowIfError();
        return new VoiceHandle(index, voice.PlayingId);
    }

    public void Stop(VoiceHandle voice)
    {
        if (!TryGetSource(voice, out var source)) return;

        source.Stop();
        Al.ThrowIfError();
    }

    public void SetVolume(VoiceHandle voice, float volume)
    {
        if (!TryGetSource(voice, out var source)) return;

        source.Gain = Math.Clamp(volume, 0f, 1f);
        Al.ThrowIfError();
    }

    public void SetLooping(VoiceHandle voice, bool loop)
    {
        if (!TryGetSource(voice, out var source)) return;

        source.Looping = loop;
        Al.ThrowIfError();
    }

    public bool IsPlaying(VoiceHandle voice) =>
        TryGetSource(voice, out var source) && source.State == AlSourceState.Playing;

    public void Dispose()
    {
        foreach (var voice in _voices)
        {
            voice.Source.Stop();
            voice.Source.Delete();
        }

        foreach (var buffer in _buffers)
        {
            buffer.Delete();
        }
        
        Context.MakeCurrent(null);
        _context.Dispose();
        _device.Dispose();
    }

    /// <summary>False if the handle is empty, or its voice has been reused for another sound.</summary>
    private bool TryGetSource(VoiceHandle handle, out AlSource source)
    {
        source = default;
        if (!handle.IsValid || _voices[handle.Index].PlayingId != handle.PlayingId)
            return false;

        source = _voices[handle.Index].Source;   // just OpenAL's id for the source, so a copy works too
        return true;
    }

    // A paused voice still belongs to its sound, so it isn't free.
    private static bool IsInUse(AlSource source) => source.State is AlSourceState.Playing or AlSourceState.Paused;

    /// <summary>
    /// A voice that isn't in use. If all are, the oldest one that isn't looping: a loop (music, ambience) is usually the
    /// oldest, and losing it is much more noticeable than losing a one-shot. A loop is only taken if all of them loop.
    /// </summary>
    private int FindFreeVoice()
    {
        int oldest = 0;
        int oldestOneShot = -1;   // -1: none found

        for (int i = 0; i < _voices.Length; i++)
        {
            ref var voice = ref _voices[i];

            if (!IsInUse(voice.Source))
                return i;

            if (voice.PlayingId < _voices[oldest].PlayingId)
                oldest = i;

            if (!voice.Source.Looping && (oldestOneShot < 0 || voice.PlayingId < _voices[oldestOneShot].PlayingId))
                oldestOneShot = i;
        }

        return oldestOneShot >= 0 ? oldestOneShot : oldest;
    }
}
