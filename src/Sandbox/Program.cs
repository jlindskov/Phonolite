using Phonolite;
using Phonolite.Core;
using Phonolite.Platform;
using Phonolite.Sandbox;

// Logging starts before the Application so its constructor can already log. (Crest: EntryPoint.h)
Log.Initialize();
Log.Core.Info($"{EngineInfo.Name} {EngineInfo.Version} starting");

using var app = new Application(new ApplicationSpecification
{
    Name = "Sandbox",
    WindowSpecification = new WindowSpecification { Title = "Sandbox", Resizable = true },
    EnableFrameCapture = args.Contains("--renderdoc"),
});
app.PushLayer(args.Contains("--cubes") ? new CubesLayer() : new SandboxLayer());
app.Run();
