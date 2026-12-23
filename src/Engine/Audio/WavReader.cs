using System.Buffers.Binary;

namespace Phonolite.Audio;

/// <summary>
/// Decoded audio. Samples go from -1 to 1, and stereo is interleaved: left, right, left, right.
/// A "frame" is one sample for every channel, so a second of audio is SampleRate frames.
/// </summary>
internal sealed record WavData(float[] Samples, int Channels, int SampleRate);

/// <summary>
/// Turns the bytes of a .wav file into float samples. Only 16-bit and 24-bit PCM, mono or stereo, for now.
/// A WAV file is a 12-byte header ("RIFF", size, "WAVE") followed by chunks: a 4-letter name, a size, then the data.
/// We need two of them: "fmt " (how to read the samples) and "data" (the samples). DAWs add others, like markers
/// and tempo, which are skipped.
/// </summary>
internal static class WavReader
{
    private const int FileHeaderSize = 12;
    private const int ChunkHeaderSize = 8;
    private const int PcmFormat = 1;
    private const int ExtensibleFormat = 0xFFFE;   // a newer, longer header that many programs use for 24-bit

    /// <exception cref="InvalidDataException">The file is broken, or a kind of WAV we don't read.</exception>
    public static WavData Read(ReadOnlySpan<byte> file)
    {
        // "..."u8 is the text as bytes, so it can be compared with the file directly.
        if (file.Length < FileHeaderSize || !file[..4].SequenceEqual("RIFF"u8) || !file[8..12].SequenceEqual("WAVE"u8))
            throw new InvalidDataException("Not a WAV file");

        int channels = 0, sampleRate = 0, bits = 0;
        var rest = file[FileHeaderSize..];

        while (rest.Length >= ChunkHeaderSize)
        {
            var name = rest[..4];
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]);   // WAV numbers are little-endian
            rest = rest[ChunkHeaderSize..];

            if (size > rest.Length)
                throw new InvalidDataException("The WAV file is cut off");
            var chunk = rest[..(int)size];

            if (name.SequenceEqual("fmt "u8))
            {
                (channels, sampleRate, bits) = ReadFormat(chunk);
            }
            else if (name.SequenceEqual("data"u8))
            {
                if (channels == 0)
                    throw new InvalidDataException("The WAV file has samples before its format");
                return new WavData(ToFloats(chunk, channels, bits), channels, sampleRate);
            }

            // Chunks start on even positions, so an odd-sized one is followed by an unused byte.
            int next = Math.Min(chunk.Length + chunk.Length % 2, rest.Length);
            rest = rest[next..];
        }

        throw new InvalidDataException("The WAV file has no samples");
    }

    private static (int Channels, int SampleRate, int Bits) ReadFormat(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length < 16)
            throw new InvalidDataException("The WAV file has a broken format chunk");

        int format = BinaryPrimitives.ReadUInt16LittleEndian(chunk);
        int channels = BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]);
        int sampleRate = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..]);

        // The extensible header keeps the real format number further in.
        if (format == ExtensibleFormat && chunk.Length >= 40)
            format = BinaryPrimitives.ReadUInt16LittleEndian(chunk[24..]);

        if (format != PcmFormat || bits is not (16 or 24))
            throw new InvalidDataException($"Only 16-bit and 24-bit PCM WAV files are supported (this one is format {format}, {bits}-bit)");
        if (channels is not (1 or 2))
            throw new InvalidDataException($"Only mono and stereo WAV files are supported (this one has {channels} channels)");
        if (sampleRate <= 0)
            throw new InvalidDataException($"The WAV file has an invalid sample rate ({sampleRate})");

        return (channels, sampleRate, bits);
    }

    private static float[] ToFloats(ReadOnlySpan<byte> data, int channels, int bits)
    {
        int bytesPerSample = bits / 8;
        int frames = data.Length / (bytesPerSample * channels);   // rounds down, dropping a half-written last frame
        var samples = new float[frames * channels];

        for (int i = 0; i < samples.Length; i++)
        {
            var sample = data.Slice(i * bytesPerSample, bytesPerSample);

            // C# has no 3-byte number, so both sizes go in the top bytes of an int. That keeps the sign right and
            // gives them the same range, so one division turns either into -1 to 1.
            int value = bits == 16
                ? sample[0] << 16 | sample[1] << 24
                : sample[0] << 8 | sample[1] << 16 | sample[2] << 24;
            samples[i] = value / 2147483648f;   // 2^31
        }

        return samples;
    }
}
