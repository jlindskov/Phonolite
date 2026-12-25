namespace Phonolite.Entities;

public sealed class Entity
{
    private List<Component> Components { get; }
    private List<EntitySystem> Systems { get; }
    
    /// <summary>The world it was added to. Set right away, even while the entity still waits to become active.</summary>
    public World? World { get; internal set; }

    /// <summary>True while the world updates it and the world systems know its components.</summary>
    public bool IsActive { get; internal set; }

    /// <summary>Where the entity is: its first spatial component. The others are below it. Null if it has none.</summary>
    public SpatialComponent? RootSpatial { get; internal set; }

    /// <summary>The entity this one is attached to, if any. It updates first.</summary>
    public Entity? ParentEntity => RootSpatial?.Parent?.Entity;

    /// <summary>Used by the world while it sorts its entities.</summary>
    internal bool IsSorted { get; set; }

    public Entity()
    {
        Components = new List<Component>();
        Systems = new List<EntitySystem>(); 
    }

    public void AddComponent(Component component)
    {
        if (component.Entity is not null)
            throw new InvalidOperationException($"{component.GetType().Name} already belongs to an entity.");

        component.Entity = this;
        Components.Add(component);
        (component as SpatialComponent)?.JoinEntity();   // before the systems hear about it, so its place is right

        foreach (var system in Systems)
            system.RegisterComponent(component);
        
        // While it waits, the world systems don't know it yet. They get all its components when it becomes active.
        if (IsActive)
            World?.RegisterComponent(component);
    }
    
    public bool RemoveComponent(Component component)
    {
        int indexToRemove = Components.IndexOf(component);
        if (indexToRemove == -1)
        {
            return false;
        }
        foreach (var system in Systems)
        {
            system.UnregisterComponent(component);
        }
        if (IsActive)
            World?.UnregisterComponent(component);
        
        (component as SpatialComponent)?.LeaveEntity();
        Components[indexToRemove].Entity = null;
        Components.RemoveAt(indexToRemove);
        
        return true;
    }
    
    public bool TryGetComponent<T>(out T? component) where T : Component
    { 
        component = null;
        foreach (var comp in Components)
        {
            if (comp is T comp1)
            {
                component = comp1;
                return true;
            }
        }

        return false; 
    }

    public T AddSystem<T>()  where T : EntitySystem, new()
    {
        foreach (var existing in Systems)
            if (existing.GetType() == typeof(T))
                throw new InvalidOperationException($"The entity already has a {typeof(T).Name}.");
        
        var system = new T();
        
        int index = 0;
        while (index < Systems.Count && Systems[index].Priority <= system.Priority)
            index++;
        Systems.Insert(index, system);

        foreach (var component in Components)
        {
            system.RegisterComponent(component);
        }
        
        return system;
    }                         

    public bool RemoveSystem(EntitySystem system)
    {
        
        int indexToRemove = Systems.IndexOf(system);
        if (indexToRemove == -1)
        {
            return false;
        }

        foreach (var component in Components)
        {
            Systems[indexToRemove].UnregisterComponent(component);
        }
        
        Systems.RemoveAt(indexToRemove);
        return true;
    }    
    
    public void UpdateSystems(UpdateStage stage, float deltaTime)
    {
        foreach (var system in Systems)
        {
            if (system.Stage != stage)
                continue;
            
            system.Update(deltaTime);
        }
    }
    
    /// <summary>
    /// Called when the entity leaves its world. What was attached to it moves up to its parent, or goes free. Everything
    /// stays where it is in the world.
    /// </summary>
    internal void DetachFromOtherEntities()
    {
        var parent = RootSpatial?.Parent;
        foreach (var component in Components)
            (component as SpatialComponent)?.HandOverOtherEntities(parent);
        RootSpatial?.Attach(null, keepWorldPlace: true);
    }
    
    internal void RegisterAllWith(WorldSystem system)
    {
        foreach (var component in Components)
            system.RegisterComponent(component);
    }
    
    internal void UnregisterAllWith(WorldSystem system)
    {
        foreach (var component in Components)
            system.UnregisterComponent(component);
    }
}