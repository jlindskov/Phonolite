namespace Phonolite.Entities;

public sealed class Entity
{
    private List<Component> Components { get; }
    private List<EntitySystem> Systems { get; }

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

        foreach (var system in Systems)
            system.RegisterComponent(component);
    }
    
    public bool RemoveComponent(Component component)
    {
        int indexToRemove = Components.FindIndex(c => c == component);
        if (indexToRemove == -1)
        {
            return false;
        }
        foreach (var system in Systems)
        {
            system.UnregisterComponent(component);
        }
        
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
        
        int indexToRemove = Systems.FindIndex(s => s == system);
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
}