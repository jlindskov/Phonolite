using Phonolite.Platform.Glfw;

namespace Phonolite.Platform;


public static class WindowFactory
{
    public static IWindow Create(WindowSpecification spec) => new GlfwWindow(spec);
}