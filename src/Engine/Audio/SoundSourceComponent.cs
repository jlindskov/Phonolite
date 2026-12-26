using Phonolite.Entities;

namespace Phonolite.Audio;

public class SoundSourceComponent : SpatialComponent
{
    public SoundHandle SoundHandle; 
    public float Volume = 1f; 
    //Not used yet
    public float Pitch = 1f;
    public SoundSettings Settings = new SoundSettings();
    public bool Loop = false;
    internal VoiceHandle Voice; 
    internal SoundState State = SoundState.Stopped;
    
    
    public void Play() => State = SoundState.ToPlay;
    public void Stop() => State = SoundState.Stopping;
}