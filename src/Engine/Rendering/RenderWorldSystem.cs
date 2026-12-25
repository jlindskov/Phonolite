using Phonolite.Entities;

namespace Phonolite.Rendering;

public sealed class RenderWorldSystem : WorldSystem
{
    private List<ModelComponent> modelComponents = new List<ModelComponent>();
    private List<MeshComponent> meshComponents = new List<MeshComponent>();
    private List<CameraComponent> cameraComponents = new List<CameraComponent>();
    private List<DirectionalLightComponent> lightComponents = new List<DirectionalLightComponent>();

    /// <summary>The first camera that was added to the world, or null if there is none.</summary>
    public CameraComponent? Camera => cameraComponents.Count > 0 ? cameraComponents[0] : null;

    /// <summary>
    /// The light for BeginScene. The shader only knows one, so it's the first that was added. Without any, only a weak
    /// ambient light is left: dark, but you can still see the shapes.
    /// </summary>
    public DirectionalLight Light =>
        lightComponents.Count > 0 ? lightComponents[0].GetLight() : new DirectionalLight { Intensity = 0f };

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

        if (component is CameraComponent cameraComponent)
        {
            cameraComponents.Add(cameraComponent);
        }

        if (component is DirectionalLightComponent lightComponent)
        {
            lightComponents.Add(lightComponent);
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

        if (component is CameraComponent cameraComponent)
        {
            cameraComponents.Remove(cameraComponent);
        }

        if (component is DirectionalLightComponent lightComponent)
        {
            lightComponents.Remove(lightComponent);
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