namespace Phonolite.Audio;


public readonly record struct SoundHandle(int Id)
{
    public bool IsValid => Id > 0;
}
