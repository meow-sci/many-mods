using StarMap.API;

namespace AgentBridge;

/// <summary>
/// StarMap entry point. The server starts before the game's <c>Main</c>, so a controller can watch the whole boot.
/// Commands that need the game run on its main thread, at the simulation point of each frame (see
/// <see cref="Bridge.AtSimPoint"/>); the after-frame hook here paces the frame rate and is the fallback pump.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    [StarMapBeforeMain]
    public void BeforeMain()
    {
        // Simulate a mod accessing KSA saves before later mods register their part XML.
        if (System.Environment.GetEnvironmentVariable("KSA_AGENT_PRELOAD_SAVE_SERIALIZERS") == "1")
        {
            _ = KSA.VehicleSaves.VehicleSerializer;
            _ = KSA.GameSaves.UniverseSerializer;
            System.Console.WriteLine("agent-bridge: preloaded KSA vehicle and universe serializers");
        }
        Bridge.Start();
    }

    [StarMapAllModsLoaded]
    public void AllModsLoaded() => Bridge.AllModsLoaded();

    [StarMapAfterOnFrame]
    public void AfterFrame(double playerTime, double dtPlayer) => Bridge.AfterFrame(playerTime, dtPlayer);

    [StarMapUnload]
    public void Unload() => Bridge.Stop();
}
