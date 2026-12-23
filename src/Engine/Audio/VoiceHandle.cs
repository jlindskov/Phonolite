namespace Phonolite.Audio;

/// <summary>
/// One playing copy of a sound, from IAudioDevice.Play. Voices are reused, so the handle also says which play it
/// belongs to: once the voice moves on to another sound, the old handle stops matching and does nothing.
/// The default handle never matches, because play ids start at 1.
/// </summary>
public readonly record struct VoiceHandle(int Index, ulong PlayingId)
{
    public bool IsValid => PlayingId > 0;
}
