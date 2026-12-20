using Phonolite;
using Phonolite.Core;
using Phonolite.Platform;

// Crest did this in EntryPoint.h before creating the Application. It moves into Application in Step 4.
Log.Initialize();

Log.Core.Info($"{EngineInfo.Name} {EngineInfo.Version} starting");


using var window = WindowFactory.Create(new WindowSpecification { Title = "Sandbox" });
window.EventRaised += e => Log.Core.Trace(e.ToString());
while (!window.CloseRequested) window.PollEvents();