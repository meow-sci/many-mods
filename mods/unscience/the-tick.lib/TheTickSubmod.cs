using MeowSci.KsaAbstractions;

namespace MeowSci.TheTickLib;

/// <summary>
/// Submod for the-tick: make chosen vessels indestructible by forces. Parts never exceed their crash
/// tolerance and whole-vehicle G-load / dynamic-pressure destruction is suppressed for exact vehicle instances.
/// </summary>
public sealed partial class TheTickSubmod : ISubmod
{
    public string Name => "The Tick";
    public string Tooltip => "Chosen vessels never break, whatever the load.";

    public static TheTickSubmod? Instance { get; private set; }

    public void Initialize() { Instance = this; }

    public void Update(double dt) => TickProtection.Prune(VehicleProvider.GetAllVehicles(includeDebris: true));

    public void RenderContent()
    {
        RenderProtectionPanel();
    }

    public void Dispose()
    {
        ResetProtection();
        if (Instance == this) Instance = null;
    }
}
