namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    private void DrawCuttingSettings()
    {
        Section("Cutting", first: true);
        bool passive = _settings.PassiveContactCutsEnabled;
        if (CheckboxRow("Cut while moving", "PassiveContactCutsEnabled", ref passive,
                "A lit blade also cuts when it touches things, not only on SWING or Slice."))
            _settings.PassiveContactCutsEnabled = passive;
    }
}
