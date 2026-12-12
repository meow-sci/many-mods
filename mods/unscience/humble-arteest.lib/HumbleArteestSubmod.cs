using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.HumbleArteestLib;

/// <summary>
/// Groups vehicle paint and engine glow as the two tabs of one "Humble Arteest" page.
/// </summary>
public sealed partial class HumbleArteestSubmod : ISubmod, MeowSci.KsaAbstractions.Persistence.ISaveParticipantSource
{
    public string Name => "Humble Arteest - Paint Stuff";
    public string Tooltip => "Paint the parts of your vessels and make engines glow.";

    private readonly VehiclePaintSubmod _vehiclePaint = new();
    private readonly EngineEmissiveSubmod _engineEmissive = new();

    public void Initialize()
    {
        _vehiclePaint.Initialize();
        _engineEmissive.Initialize();
    }

    public void Update(double dt)
    {
        _vehiclePaint.Update(dt);
        _engineEmissive.Update(dt);
    }

    private static readonly string[] TabNames = { "VESSEL PAINT", "ENGINE GLOW" };
    private int _tab;

    public void RenderContent()
    {
        ConsoleUi.Tabs("ha-tabs", TabNames, ref _tab);
        ConsoleUi.Gap();
        if (_tab == 0) _vehiclePaint.RenderContent();
        else _engineEmissive.RenderContent();
    }

    public void Dispose()
    {
        _vehiclePaint.Dispose();
        _engineEmissive.Dispose();
    }

}
