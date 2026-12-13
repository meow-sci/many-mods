using Purr2D2.Core;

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
        int interval = _settings.SliceIntervalMs;
        if (DragIntRow("Time between cuts", "SliceIntervalMs", ref interval,
                SaberLimits.MinimumSliceIntervalMs, SaberLimits.MaximumSliceIntervalMs, 1, " ms",
                "After a cut, the blade passes through whatever it touches next for this long. Raise it for fewer pieces."))
            _settings.SliceIntervalMs = interval;
    }
}
