using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.KitchenSinkLib;

public sealed partial class KitchenSinkSubmod
{
    private static void RenderIvaCamera()
    {
        ConsoleUi.Section("IVA camera");
        bool enabled = IvaCameraUnlock.Enabled;
        bool canEnable = IvaCameraUnlock.CanEnable(out string reason);
        if (ConsoleUi.CheckboxRow("Leave the seat", "ks-cam", ref enabled, "Fly the camera around the cabin with the free camera controls.")
            && (!enabled || canEnable))
        {
            if (enabled) IvaCameraUnlock.Enable();
            else IvaCameraUnlock.Disable();
        }
        enabled = IvaCameraUnlock.Enabled;
        if (!enabled && !canEnable) ConsoleUi.Hint(reason);
        if (IvaCameraUnlock.LastError != null) ConsoleUi.Error(IvaCameraUnlock.LastError);
        if (!enabled) return;
        float speed = (float)IvaCameraUnlock.Speed;
        if (ConsoleUi.DragRow("Move speed", "ks-cam-speed", ref speed, 0.01f, 100f, 0.01f, 2, " m/s"))
            IvaCameraUnlock.Speed = speed;
        ConsoleUi.Hint("Hold the left mouse button to look, scroll to change the speed, Alt frees the cursor.");
    }
}
