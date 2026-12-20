namespace Phonolite.Events;


public abstract class Event
{
    public bool Handled { get; set; }
    public override string ToString() => GetType().Name; 
}