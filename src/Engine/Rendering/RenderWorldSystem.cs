using Phonolite.Entities;

namespace Phonolite.Rendering;

public sealed class RenderWorldSystem : WorldSystem
{
    private List<ModelComponent> modelComponents = new List<ModelComponent>();
    private List<MeshComponent> meshComponents = new List<MeshComponent>();

    protected internal override void RegisterComponent(Component component)
    {
        if (component is MeshComponent meshComponent)
        {
            meshComponents.Add(meshComponent);
        }

        if (component is ModelComponent modelComponent)
        {
            modelComponents.Add(modelComponent);
        }
    }

    protected internal override void UnregisterComponent(Component component)
    {
        if (component is MeshComponent meshComponent)
        {
            meshComponents.Remove(meshComponent);
        }

        if (component is ModelComponent modelComponent)
        {
            modelComponents.Remove(modelComponent);
        }
    }

    protected internal override void Update(float deltaTime)
    {
       
    }

    public void Render(IRenderContext context)
    {
        foreach (var meshComp in meshComponents)
        {
            context.DrawMesh(meshComp.Mesh, meshComp.WorldMatrix,  meshComp.Material);
        }

        foreach (var modelComp in modelComponents)
        {
            context.DrawModel(modelComp.Model, modelComp.WorldMatrix);
        }
    }
}