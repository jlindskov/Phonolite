namespace Phonolite.Audio;

public static class SoundLoader
{
    public static SoundHandle Load(IAudioDevice device, string path)
    {
        var fullPath = Path.Combine(AppContext.BaseDirectory, "assets", path);

        var data = File.ReadAllBytes(fullPath);

        WavData waveData;
        try
        {
            waveData = WavReader.Read(data);
        }
        catch (InvalidDataException e)
        {
            // WavReader only sees bytes, so add which file it was.
            throw new InvalidOperationException($"Failed sound load. {e.Message}. Path: {fullPath}", e);
        }

        return device.CreateSound(waveData.Samples, waveData.Channels, waveData.SampleRate, path);
    }
    
}