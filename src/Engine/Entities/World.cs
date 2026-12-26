using System.Runtime.InteropServices;
using Phonolite.Core;

namespace Phonolite.Entities;

public sealed class World
{
    private readonly List<Entity> _entities = new();
    private List<WorldSystem> Systems { get;} = new();

    // Add and Remove can be called by a system while Update loops over the entities, so they only write down what should
    // happen. An entity is in one of these lists only while it waits.
    private readonly List<Entity> _toAdd = new();
    private readonly List<Entity> _toRemove = new();

    private readonly List<Entity> _sorted = new();   // only used while sorting, kept so it doesn't allocate each time
    private bool _orderChanged;

    /// <summary>
    /// The active entities, attached ones after their parent. A span, so looping over it every frame doesn't allocate.
    /// Add and Remove are safe while looping, because they wait for the next Update.
    /// </summary>
    public ReadOnlySpan<Entity> Entities => CollectionsMarshal.AsSpan(_entities);

    /// <summary>The entity becomes active at the start of the next Update.</summary>
    public void Add(Entity entity)
    {
        // Removed and added again before the removal happened: it just stays.
        if (entity.World == this && _toRemove.Remove(entity))
            return;

        if (entity.World is not null)
            throw new InvalidOperationException("Entity already belongs to a world.");

        entity.World = this;
        _toAdd.Add(entity);
    }

    /// <summary>
    /// The entity leaves at the start of the next Update, and is still updated until then. Does nothing if it isn't in
    /// this world, or is already leaving.
    /// </summary>
    public void Remove(Entity entity)
    {
        if (entity.World != this)
            return;

        // Added and removed before it became active: no world system ever hears about it.
        if (_toAdd.Remove(entity))
        {
            entity.DetachFromOtherEntities();
            entity.World = null;
            return;
        }

        if (!_toRemove.Contains(entity))
            _toRemove.Add(entity);
    }

    public void AddSystem(WorldSystem system)
    {
        if (system.World is not null)
            throw new InvalidOperationException($"{system.GetType().Name} already belongs to a world.");

        foreach (var existing in Systems)
            if (existing.GetType() == system.GetType())
                throw new InvalidOperationException($"The world already has a {system.GetType().Name}.");
        
        int index = 0;
        while (index < Systems.Count && Systems[index].Priority <= system.Priority)
            index++;

        system.World = this; 
        foreach (var entity in _entities)
        {
            entity.RegisterAllWith(system);
        }
        Systems.Insert(index, system);
    }

    public void RemoveSystem(WorldSystem system)
    {
            int indexToRemove = Systems.IndexOf(system);
            if (indexToRemove == -1)
            {
                return;
            }

            foreach (var entity in _entities)
            {
                entity.UnregisterAllWith(Systems[indexToRemove]);
            }
            Systems[indexToRemove].World = null;
            Systems.RemoveAt(indexToRemove);
    }

    public void Update(float deltaTime)
    {
        ApplyChanges();
        RunStage(UpdateStage.Update, deltaTime);
        RunStage(UpdateStage.LateUpdate, deltaTime);
    }

    /// <summary>Called by an entity in this world when it gets a new component.</summary>
    internal void RegisterComponent(Component component)
    {
        foreach (var system in Systems)
            system.RegisterComponent(component);
    }

    /// <summary>Called by an entity in this world just before it loses a component.</summary>
    internal void UnregisterComponent(Component component)
    {
        foreach (var system in Systems)
            system.UnregisterComponent(component);
    }

    // Taken out of the waiting list one at a time, not with foreach: a system may add or remove entities while it
    // registers a component, and that changes these lists.
    private void ApplyChanges()
    {
        while (_toRemove.Count > 0)
        {
            var entity = _toRemove[0];
            _toRemove.RemoveAt(0);
            Deactivate(entity);
        }

        while (_toAdd.Count > 0)
        {
            var entity = _toAdd[0];
            _toAdd.RemoveAt(0);
            Activate(entity);
        }

        if (_orderChanged)
            SortParentsFirst();
    }

    /// <summary>Called when an entity is attached to another one, or let go. Takes effect in the next Update.</summary>
    internal void EntityOrderChanged() => _orderChanged = true;

    // An attached entity must update after its parent, or it would be one frame behind. The rest keep their order.
    private void SortParentsFirst()
    {
        _orderChanged = false;
        foreach (var entity in _entities)
            entity.IsSorted = false;

        _sorted.Clear();
        foreach (var entity in _entities)
            AddAfterParent(entity);

        _entities.Clear();
        _entities.AddRange(_sorted);
        _sorted.Clear();
    }

    private void AddAfterParent(Entity entity)
    {
        if (entity.IsSorted)
            return;
        entity.IsSorted = true;

        // A parent that isn't active here isn't updated by us, so there's nothing to wait for.
        if (entity.ParentEntity is { IsActive: true } parent && parent.World == this)
            AddAfterParent(parent);
        _sorted.Add(entity);
    }

    private void Activate(Entity entity)
    {
        _entities.Add(entity);
        entity.IsActive = true;
        _orderChanged = true;

        foreach (var system in Systems)
            entity.RegisterAllWith(system);
    }

    private void Deactivate(Entity entity)
    {
        foreach (var system in Systems)
            entity.UnregisterAllWith(system);

        entity.DetachFromOtherEntities();
        _entities.Remove(entity);
        entity.IsActive = false;
        entity.World = null;
    }

    private void RunStage(UpdateStage stage, float deltaTime)
    {
        using (Profiler.Scope("Entity systems"))
        {
            foreach (var entity in _entities)
            {
                entity.UpdateSystems(stage, deltaTime);
            }
        }

        foreach (var system in Systems)
        {
            if (system.Stage != stage)
                continue;
            using (Profiler.Scope(system.GetType().Name))
                system.Update(deltaTime);
        }
    }
}