using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.KitchenSinkLib;

/// <summary>
/// Submod for kitchen-sink: a collection of one-off hacks and fixes for KSA.
/// </summary>
public sealed partial class KitchenSinkSubmod : ISubmod
{
    public string Name => "Kitchen Sink";
    public string Tooltip => "One-off hacks and fixes.";

    public static KitchenSinkSubmod? Instance { get; private set; }

    public void Initialize() { Instance = this; }

    public void Update(double dt)
    {
        GLoadProtection.Prune(VehicleProvider.GetAllVehicles(includeDebris: true));
        IvaCameraUnlock.Update();
    }

    public void RenderContent()
    {
        RenderInteriors();
        RenderIvaCamera();
        RenderGLoadProtection();
        RenderEditorFix();
    }

    private static void RenderInteriors()
    {
        ConsoleUi.Section("Interiors", first: true);
        bool always = IvaForceRender.Enabled;
        if (ConsoleUi.CheckboxRow("Always show interiors", "ks-iva", ref always, "Draws cabins in every camera, not only from the seat."))
            IvaForceRender.Enabled = always;

        bool glass = CapsuleGlassExperiment.Enabled, available = CapsuleGlassExperiment.IsAvailable;
        if (ConsoleUi.CheckboxRow("See-through capsule windows", "ks-glass", ref glass,
                "Experimental, for the medium (Gemini) capsule: its two front windows show the cabin. The glass is strongly tinted.")
            && (available || !glass))
            CapsuleGlassExperiment.SetEnabled(glass);
        if (!available) ConsoleUi.Warning("See-through windows do not work with this KSA build.");
    }

    private string? _editorStatus;

    private void RenderEditorFix()
    {
        ConsoleUi.Section("Vehicle editor");
        var parts = Program.Editor?.EditingSpace?.Parts;
        if (ConsoleUi.Button("REFRESH PARTS", ConsoleUi.ButtonColumn(2), id: "ks-refresh", enabled: parts != null,
                tip: "Brings back parts that the editor stopped drawing.") && parts != null)
        {
            parts.ReinitializeDerivedValues(parts.States);
            _editorStatus = "Parts refreshed.";
        }
        if (parts == null)
        {
            _editorStatus = null;
            ConsoleUi.Hint("Open the vehicle editor to use this.");
        }
        ConsoleUi.Message(_editorStatus, isError: false);
    }

    public void Dispose()
    {
        CapsuleGlassExperiment.SetEnabled(false);
        IvaCameraUnlock.Disable();
        IvaCameraUnlock.Reset();
        ResetGLoadProtection();
        if (Instance == this) Instance = null;
    }
}
