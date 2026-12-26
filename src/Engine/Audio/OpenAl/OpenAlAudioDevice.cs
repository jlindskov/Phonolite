using System.Diagnostics;
using System.Runtime.InteropServices;
using Brutal.Numerics;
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

            Al.DistanceModel = AlDistanceModel.InverseDistanceClamped;   // the curve described in SoundSettings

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

    public VoiceHandle Play(SoundHandle sound, float volume = 1f, bool loop = false) =>
        Start(sound, null, new SoundSettings(), volume, loop);

    public VoiceHandle Play(SoundHandle sound, float3 position, SoundSettings settings, float volume = 1f, bool loop = false) =>
        Start(sound, position, settings, volume, loop);

    private VoiceHandle Start(SoundHandle sound, float3? position, SoundSettings settings, float volume, bool loop)
    {
        if (!sound.IsValid) return default;

        int index = FindFreeVoice();
        ref var voice = ref _voices[index];

        voice.Source.Stop();
        voice.Source.Buffer = _buffers[sound.Id - 1];
        // A voice keeps its settings from the last sound, so set all of them every time.
        voice.Source.Gain = Math.Clamp(volume, 0f, 1f);
        voice.Source.Looping = loop;
        // Without a position it's at zero, measured from the listener: it moves along with the ears, so it always sounds
        // the same.
        voice.Source.SourceRelative = position is null;
        voice.Source.Position = position ?? float3.Zero;
        voice.Source.Spatialize = position is null ? AlSpatializeMode.Auto : AlSpatializeMode.On;   // On: stereo too
        ApplySettings(voice.Source, settings);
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

    public void SetPosition(VoiceHandle voice, float3 position)
    {
        // SourceRelative means it was started without a position.
        if (!TryGetSource(voice, out var source) || source.SourceRelative) return;

        source.Position = position;
        Al.ThrowIfError();
    }

    public void SetSettings(VoiceHandle voice, SoundSettings settings)
    {
        if (!TryGetSource(voice, out var source) || source.SourceRelative) return;

        ApplySettings(source, settings);
        Al.ThrowIfError();
    }

    // OpenAL refuses negative numbers.
    private static void ApplySettings(AlSource source, SoundSettings settings)
    {
        source.ReferenceDistance = Math.Max(settings.MinDistance, 0f);
        source.MaxDistance = Math.Max(settings.MaxDistance, 0f);
        source.SourceRadius = Math.Max(settings.Radius, 0f);
    }

    public void SetListener(float3 position, float3 forward, float3 up)
    {
        Al.Listener.Position = position;

        // Something scaled to 0 has no direction. Then the ears stay turned the way they were.
        if (float3.Cross(forward, up).LengthSquared() > 0f)
            Al.Listener.Orientation = (forward, up);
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

    public SoundState GetState(VoiceHandle voice)
    {
        if (!TryGetSource(voice, out var source)) return default;

        switch (source.State)
        {
            case AlSourceState.Initial:
                return  SoundState.ToPlay;
            case AlSourceState.Playing:
                return SoundState.Playing;
            case AlSourceState.Paused:
                return SoundState.Paused; 
            case AlSourceState.Stopped:
                return SoundState.Stopped;
            default:
                throw new ArgumentOutOfRangeException();
        }
      

    }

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
