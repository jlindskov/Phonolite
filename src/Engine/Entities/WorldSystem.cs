namespace Phonolite.Entities;

public abstract class WorldSystem
{
    public World? World { get; internal set; }
    
    public virtual UpdateStage Stage => UpdateStage.Update;
    public virtual int Priority => 0;   // lower runs first

    protected internal abstract void RegisterComponent(Component component);
    protected internal abstract void UnregisterComponent(Component component);
    protected internal abstract void Update(float deltaTime);
}