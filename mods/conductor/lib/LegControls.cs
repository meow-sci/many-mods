using KSA;

namespace MeowSci.ConductorLib;

public static class LegControls
{
    // Other deployable parts (including light mounts) use the same module type.
    public static bool IsLeg(KeyframeAnimationModule animation) =>
        animation.TemplateId == "LandingLegAnimation";

    // KSA saves rounded animation times. Use the commanded endpoint so another
    // click can reverse travel immediately, even before the legs finish moving.
    public static bool? AllDeployed(Vehicle v)
    {
        bool found = false;
        foreach (var animation in v.Parts.Modules.Get<KeyframeAnimationModule>())
        {
            if (!IsLeg(animation)) continue;
            found = true;
            if (animation.TimeGoal < animation.Shared.Duration - .0001f) return false;
        }
        return found ? true : null;
    }

    public static void ToggleAll(Vehicle v)
    {
        if (v.IsDisposed || !v.IsControllable || AllDeployed(v) is not bool down) return;
        foreach (var animation in v.Parts.Modules.Get<KeyframeAnimationModule>())
            if (IsLeg(animation)) animation.TimeGoal = down ? 0 : animation.Shared.Duration;
    }
}
