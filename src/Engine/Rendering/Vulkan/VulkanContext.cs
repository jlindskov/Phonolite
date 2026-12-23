using System.Runtime.InteropServices;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;
using Phonolite.Core;
using Phonolite.Platform;
// Inside namespace Phonolite.Rendering.Vulkan, the word "Vulkan" means our namespace, not BRUTAL's static
// class (the same clash as Glfw in Step 2), so BRUTAL's entry point gets an alias.
using VulkanApi = Brutal.VulkanApi.Vulkan;

namespace Phonolite.Rendering.Vulkan;

/// <summary>
/// The long-lived Vulkan objects: instance, validation messenger, surface, physical device, device,
/// queue and VMA allocator. This replaces what vk-bootstrap did in Crest.
/// Created once; destroyed in reverse order in Dispose.
/// </summary>
internal sealed unsafe class VulkanContext : IDisposable
{
#if DEBUG
    private const bool ValidationRequested = true;
#else
    private const bool ValidationRequested = false;
#endif

    public Instance Instance { get; }
    public VkSurfaceKHR Surface { get; }
    public PhysicalDevice PhysicalDevice { get; }
    public string DeviceName { get; }
    public DeviceEx Device { get; }   // BRUTAL's Device plus helpers; its ImGui backend needs this type
    public Queue GraphicsQueue { get; }
    public int GraphicsQueueFamily { get; }
    public VmaAllocator Allocator { get; }

    /// <summary>The most samples anisotropic filtering may take (usually 16), or 1 if the GPU can't do it.</summary>
    public float MaxAnisotropy { get; }

    private readonly bool _validationEnabled;
    private readonly VkDebugUtilsMessengerEXT _debugMessenger;
    private bool _disposed;

    public VulkanContext(IVulkanSurfaceSource surfaceSource)
    {
        // Load BRUTAL's Vulkan loader before GLFW asks for Vulkan functions (GLFW can't find it on its own).
        // Same line as DemoVulkan.cs.
        _ = VulkanApi.GetInstanceProcAddr;

        // ---- Instance (+ validation) ----

        var extensions = new HashSet<string>(surfaceSource.RequiredVulkanInstanceExtensions);
        VulkanHelpers.AddPlatformRequiredExtensions(extensions); // portability enumeration on macOS
        var layers = new HashSet<string>();

        _validationEnabled = ValidationRequested && VulkanHelpers.Validation.IsSupported;
        if (ValidationRequested && !_validationEnabled)
            Log.Core.Warning("Vulkan validation layer not found (install the Vulkan SDK). Running without validation.");

        if (_validationEnabled)
        {
            VulkanHelpers.AddValidationLayers(layers);
            // Only debug utils. VulkanHelpers.AddDebugExtensions also adds the old VK_EXT_debug_report,
            // which isn't needed and isn't available everywhere.
            extensions.Add(VK.EXT_DEBUG_UTILS_EXTENSION_NAME);
        }

        // BRUTAL's ready-made callback: an [UnmanagedCallersOnly] C# method that Vulkan calls through a
        // function pointer. It logs errors and warnings through BRUTAL's "Vulkan" log category, which
        // Brutal.Logging routes into our console log.
        var messengerInfo = VulkanHelpers.BuildDefaultDebugMessengerCreateInfo(
            new PfnVkDebugUtilsMessengerCallbackEXT(&VulkanHelpers.DebugUtilsMessengerCallbacks.Default)
        );

        Instance = VulkanApi.CreateInstance(
            new Instance.CreateInfo
            {
                AppInfo = new VkApplicationInfo { ApiVersion = (int)VulkanHelpers.Api.VERSION_1_3 },
                Flags = VulkanHelpers.GetPlatformRequiredInstanceCreateFlags(),
                EnabledExtensions = extensions,
                EnabledLayers = layers,
                // Chaining the messenger info here also reports problems in instance creation/destruction itself.
                Next = _validationEnabled ? &messengerInfo : null,
            }
        );

        if (_validationEnabled)
            _debugMessenger = Instance.CreateDebugUtilsMessengerEXT(messengerInfo, null);

        // ---- Surface (from the window, through IVulkanSurfaceSource) ----

        Surface = new VkSurfaceKHR((nint)surfaceSource.CreateVulkanSurface(Instance.VkHandle));

        // ---- Physical device ----

        (PhysicalDevice, GraphicsQueueFamily, DeviceName) = PickPhysicalDevice();

        // ---- Device + queue ----

        var deviceExtensions = new HashSet<string>();
        VulkanHelpers.AddSwapchainExtensions(deviceExtensions);
        VulkanHelpers.AddMandatoryIfSupportedDeviceExtensions(deviceExtensions, PhysicalDevice);

        // SV_VertexID compiles to VertexIndex - BaseVertex in Slang, which needs this (Crest enabled it too).
        var features11 = new VkPhysicalDeviceVulkan11Features
        {
            ShaderDrawParameters = true,
        };

        // Buffer device addresses: shaders read buffers through pointers (vertex pulling, as in Crest).
        var features12 = new VkPhysicalDeviceVulkan12Features
        {
            Next = &features11,
            BufferDeviceAddress = true,
            // Lets buffer data use C-style packing (float3 = 12 bytes), which -fvk-use-scalar-layout in
            // Shaders.targets compiles to. Without it, validation rejects any shader reading such a struct.
            ScalarBlockLayout = true,
            // Bindless textures (VulkanBindlessTextures): an array without a fixed size in the shader, with slots
            // that may be empty and may be filled while the array is in use.
            RuntimeDescriptorArray = true,
            DescriptorBindingPartiallyBound = true,
            DescriptorBindingSampledImageUpdateAfterBind = true,
        };

        // Both are core (and required) in Vulkan 1.3, but still have to be switched on.
        // The chain runs device -> 1.3 -> 1.2 -> 1.1, linked through Next (pNext in C++).
        var features13 = new VkPhysicalDeviceVulkan13Features
        {
            Next = &features12,
            DynamicRendering = true,
            Synchronization2 = true,
        };

        // Anisotropic filtering is optional in Vulkan, so only switch it on if the GPU has it.
        var features10 = new VkPhysicalDeviceFeatures
        {
            SamplerAnisotropy = PhysicalDevice.GetFeatures().SamplerAnisotropy,
        };
        MaxAnisotropy = features10.SamplerAnisotropy ? PhysicalDevice.GetProperties().Limits.MaxSamplerAnisotropy : 1f;

        float priority = 1.0f;
        Device = PhysicalDevice.CreateDevice(
            new DeviceEx.CreateInfo
            {
                Extensions = deviceExtensions,
                QueueCreateInfos =
                [
                    new VkDeviceQueueCreateInfo
                    {
                        QueueFamilyIndex = GraphicsQueueFamily,
                        QueueCount = 1,
                        QueuePriorities = &priority,
                    },
                ],
                Features = &features10,   // the original 1.0 features have their own field, outside the chain
                Next = &features13,
            }
        );

        GraphicsQueue = Device.GetQueue(GraphicsQueueFamily, 0);

        // ---- VMA ----

        Allocator = Device.CreateVmaAllocator(
            new VmaAllocatorCreateInfo
            {
                Instance = Instance,
                PhysicalDevice = PhysicalDevice,
                Device = Device,
                // Lets VMA hand out memory that ShaderDeviceAddressBit buffers can take an address of.
                Flags = VmaAllocatorCreateFlags.BufferDeviceAddressBit,
                VulkanApiVersion = (uint)VulkanHelpers.Api.VERSION_1_3,
            }
        );

        Log.Core.Info($"Vulkan 1.3 on {DeviceName} (queue family {GraphicsQueueFamily}, validation {(_validationEnabled ? "on" : "off")})");
    }

    /// <summary>
    /// Picks the best GPU that can do Vulkan 1.3, has a swapchain, and has one queue family that can both draw
    /// and present to our surface. Prefers a discrete GPU over an integrated one (laptops have both).
    /// </summary>
    private (PhysicalDevice Device, int QueueFamily, string Name) PickPhysicalDevice()
    {
        (PhysicalDevice Device, int QueueFamily, string Name, int Score)? best = null;

        foreach (var candidate in Instance.PhysicalDevices)
        {
            var properties = candidate.GetProperties();
            // DeviceName is a fixed byte[256] C string inside the struct.
            string name = Marshal.PtrToStringUTF8((nint)properties.DeviceName) ?? "unknown GPU";

            if (properties.ApiVersion < (int)VulkanHelpers.Api.VERSION_1_3)
            {
                Log.Core.Trace($"Skipping {name}: no Vulkan 1.3");
                continue;
            }

            if (!candidate.SupportsExtension(VK.KHR_SWAPCHAIN_EXTENSION_NAME))
            {
                Log.Core.Trace($"Skipping {name}: no swapchain support");
                continue;
            }

            int queueFamily = FindGraphicsAndPresentQueueFamily(candidate);
            if (queueFamily < 0)
            {
                Log.Core.Trace($"Skipping {name}: no queue family that can draw and present");
                continue;
            }

            int score = properties.DeviceType switch
            {
                VkPhysicalDeviceType.DiscreteGpu => 3,
                VkPhysicalDeviceType.IntegratedGpu => 2,
                VkPhysicalDeviceType.VirtualGpu => 1,
                _ => 0,
            };
            Log.Core.Trace($"GPU candidate: {name} ({properties.DeviceType})");

            if (best is null || score > best.Value.Score)
                best = (candidate, queueFamily, name, score);
        }

        if (best is not { } chosen)
            throw new InvalidOperationException("No GPU supports Vulkan 1.3 with a swapchain and a graphics+present queue");

        return (chosen.Device, chosen.QueueFamily, chosen.Name);
    }

    /// <summary>One queue that draws and presents keeps synchronisation simple (as in Crest and DemoVulkan).</summary>
    private int FindGraphicsAndPresentQueueFamily(PhysicalDevice physicalDevice)
    {
        var families = new VkQueueFamilyProperties[physicalDevice.GetQueueFamilyProperties_Count()];
        physicalDevice.GetQueueFamilyProperties_Write(families);

        for (int i = 0; i < families.Length; i++)
        {
            bool graphics = (families[i].QueueFlags & VkQueueFlags.GraphicsBit) != 0;
            if (graphics && physicalDevice.GetSurfaceSupportKHR(i, Surface))
                return i;
        }
        return -1;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        // Reverse order of creation. The messenger goes almost last so validation can still report
        // anything we forgot to destroy on the device.
        Device.WaitIdle();
        Device.DestroyVmaAllocator(Allocator);
        Device.Dispose();
        Instance.DestroySurfaceKHR(Surface, null);
        if (_validationEnabled)
            Instance.DestroyDebugUtilsMessengerEXT(_debugMessenger, null);
        Instance.Dispose();

        Log.Core.Info("Vulkan shut down");
    }
}
