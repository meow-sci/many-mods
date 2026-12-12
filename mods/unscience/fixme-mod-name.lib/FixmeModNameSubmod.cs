using System;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.FixmeModNameLib;

/// <summary>
/// Example feature: one page with a section, a switch and a button. <c>SubmodWindow</c> (here) or the Unscience Toolbox
/// draws the window round it in the game's console style; see <c>shared/ConsoleUi/README.md</c> for the controls.
/// </summary>
public sealed class FixmeModNameSubmod : ISubmod
{
    private bool _enabled;

    public string Name => "Fixme Mod Name";
    public string Tooltip => "One short line on what it does.";

    public void Initialize() { }

    public void Update(double dt) { }

    public void RenderContent()
    {
        ConsoleUi.Section("Thing", first: true);
        ConsoleUi.CheckboxRow("Enabled", "fixme-enabled", ref _enabled);
        if (ConsoleUi.Button("PRESS ME", ConsoleUi.ButtonColumn(2), id: "fixme-press")) Console.WriteLine("fixme-mod-name: button pressed");
    }

    public void Dispose() { }
}
