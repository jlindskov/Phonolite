using Phonolite.Entities;

namespace Phonolite.Audio;

public class AudioWorldSystem(IAudioDevice device) : WorldSystem
{
    private List<SoundListenerComponent> _listeners = new List<SoundListenerComponent>();
    private List<SoundSourceComponent> _soundSourceComponents = new List<SoundSourceComponent>(); 
    public override UpdateStage Stage => UpdateStage.LateUpdate;
    
    protected internal override void RegisterComponent(Component component)
    {
        if (component is SoundSourceComponent soundComponent)
        {
            _soundSourceComponents.Add(soundComponent);
        }

        if (component is SoundListenerComponent listenerComponent)
        {
          _listeners.Add(listenerComponent);
        }
    }

    protected internal override void UnregisterComponent(Component component)
    {
        if (component is SoundSourceComponent soundComponent)
        {
            if (soundComponent.Loop)
            {
                device.Stop(soundComponent.Voice);
            }
            soundComponent.State = SoundState.Stopped;
            soundComponent.Voice = default;
            
            _soundSourceComponents.Remove(soundComponent);
        }

        if (component is SoundListenerComponent listenerComponent)
        {
            _listeners.Remove(listenerComponent);
        }
    }

    protected internal override void Update(float deltaTime)
    {
        foreach (var listenerComponent in _listeners)
        {
            //Only support one for now. 
            device.SetListener(listenerComponent.WorldPosition, listenerComponent.WorldForward, listenerComponent.WorldUp);
            break;
        }

        foreach (var soundSource in _soundSourceComponents)
        {
            switch (soundSource.State)
            {
                case SoundState.ToPlay:
                    device.Stop(soundSource.Voice);
                    var voice = device.Play(soundSource.SoundHandle, soundSource.WorldPosition,
                        soundSource.Settings, soundSource.Volume, soundSource.Loop);
                    
                    soundSource.Voice = voice;
                    soundSource.State = SoundState.Playing;
                    Update(soundSource);
                    break;
                case SoundState.Playing:
                    if (!device.IsPlaying(soundSource.Voice))
                    {
                       soundSource.State = SoundState.Stopped;
                    }
                    Update(soundSource);
                    break;
                case SoundState.Stopping:
                    if (device.IsPlaying(soundSource.Voice))
                    {
                        device.Stop(soundSource.Voice);
                        soundSource.State = SoundState.Stopped;
                        soundSource.Voice = default; 
                    }
                    Update(soundSource);
                    break;
                case SoundState.Stopped:
                    break;
                case SoundState.Paused:
                    break;
              
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }

    private void Update(SoundSourceComponent soundSource)
    {
        device.SetPosition(soundSource.Voice, soundSource.WorldPosition);
        device.SetSettings(soundSource.Voice,soundSource.Settings);
        device.SetLooping(soundSource.Voice, soundSource.Loop);
        device.SetVolume(soundSource.Voice, soundSource.Volume);
    }
}