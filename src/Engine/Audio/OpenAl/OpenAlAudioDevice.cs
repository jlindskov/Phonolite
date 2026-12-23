using System.Diagnostics;
using System.Runtime.InteropServices;
using Phonolite.Core;

namespace Phonolite.Audio.OpenAl;

using Brutal.OpenAlApi;

internal sealed class OpenAlAudioDevice : IAudioDevice
{
    public string DeviceName { get; }

    private readonly Device _device;
    private readonly Context _context;
    private readonly AlSource _source;   // the one voice, for now
    private readonly List<AlBuffer> _buffers = new List<AlBuffer>();

    public OpenAlAudioDevice()
    {
        _device = Alc.OpenDevice();

        try
        {
            _context = _device.CreateContext();
            _context.MakeCurrent();
            DeviceName = _device.AllDevicesSpecifier ?? "UnknownDevice";
            _source = Al.GenSource();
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

    public void Play(SoundHandle sound)
    {
        if (!sound.IsValid) return;
       
        _source.Stop();
        _source.Buffer = _buffers[sound.Id - 1];
        _source.Play();
        Al.ThrowIfError();
    }
    
    public void Dispose()
    {
        _source.Stop();
        _source.Delete();

        foreach (var buffer in _buffers)
        {
            buffer.Delete();
        }
        
        Context.MakeCurrent(null);
        _context.Dispose();
        _device.Dispose();
    }

}