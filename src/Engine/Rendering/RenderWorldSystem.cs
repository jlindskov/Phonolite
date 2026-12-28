using System.Runtime.InteropServices;
using Phonolite.Entities;

namespace Phonolite.Rendering;

public sealed class RenderWorldSystem : WorldSystem
{
    private List<ModelComponent> modelComponents = new List<ModelComponent>();
    private List<MeshComponent> meshComponents = new List<MeshComponent>();
    private List<CameraComponent> cameraComponents = new List<CameraComponent>();
    private List<DirectionalLightComponent> directionalLightComponents = new List<DirectionalLightComponent>();
    private List<PointLightComponent> pointLightComponents = new List<PointLightComponent>();
    private List<PointLight> pointLights = new List<PointLight>();
    /// <summary>The first camera that was added to the world, or null if there is none.</summary>
    public CameraComponent? Camera => cameraComponents.Count > 0 ? cameraComponents[0] : null;

    /// <summary>
    /// The light for BeginScene. The shader only knows one, so it's the first that was added. Without any, only a weak
    /// ambient light is left: dark, but you can still see the shapes.
    /// </summary>
    public DirectionalLight Light =>
        directionalLightComponents.Count > 0 ? directionalLightComponents[0].GetLight() : new DirectionalLight { Intensity = 0f };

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
            directionalLightComponents.Add(lightComponent);
        }
        
        if (component is PointLightComponent pointLightComponent)
        {
            pointLightComponents.Add(pointLightComponent);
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
            directionalLightComponents.Remove(lightComponent);
        }
        
        if (component is PointLightComponent pointLightComponent)
        {
            pointLightComponents.Remove(pointLightComponent);
        }
    }
    
    /// <summary>All point lights as they are right now, for BeginScene. Only valid until the next call.</summary>
    public ReadOnlySpan<PointLight> GetPointLights()
    {
        pointLights.Clear();

        foreach (var lightComponent in pointLightComponents)
        {
            pointLights.Add(lightComponent.GetLight());
        }
      
        return CollectionsMarshal.AsSpan(pointLights);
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