using Brutal.Numerics;
using KSA;

namespace MeowSci.ConductorLib;

public static class LightControls
{
    // KSA gives identical parts the same template. Only an edited emitter gets a private
    // copy. KSA's renderer reads these values directly, including after the HUD closes.
    private sealed class Tint : ColorRgbReference
    {
        public void Set(float3 rgb)
        {
            R = rgb.X;
            G = rgb.Y;
            B = rgb.Z;
            Value = rgb;
        }
    }

    private sealed class Instance : LightModule.TemplateData
    {
        public readonly LightModule.TemplateData Original;
        public int Percent = 100;
        public bool Muted;

        public Instance(LightModule.TemplateData source)
        {
            Original = source;
            Key = source.Key;
            Type = source.Type;
            Transform = source.Transform;
            Range = source.Range;
            InnerAngle = source.InnerAngle;
            OuterAngle = source.OuterAngle;
            DisableInIva = source.DisableInIva;
            RayTracing = source.RayTracing;
            Intensity.Value = source.Intensity.Value;
            var tint = new Tint();
            tint.Set(source.ColorRgb);
            ColorRgb = tint;
        }

        public void Apply() => Intensity.Value = Muted ? 0 : Original.Intensity.Value * (Percent / 100f);
    }

    private static Instance Edit(LightModule light)
    {
        if (light.Template is Instance current) return current;
        var local = new Instance(light.Template);
        light.Template = local;
        return local;
    }

    private static bool Editable(Vehicle v, LightModule light) =>
        !v.IsDisposed && v.IsControllable && light.Parent.FullPart.Tree == v.Parts;

    // Match LightModule.IsActive's switch lookup. DisableInIva fill lights ignore the circuit.
    public static PowerConsumer? Circuit(LightModule light)
    {
        if (light.Template.DisableInIva) return null;
        var part = light.Parent.FullPart;
        var power = part.LightSwitch;
        return power != null && power.Parent.Tree == part.Tree ? power : null;
    }

    public static bool On(LightModule light) =>
        light.Template is not Instance { Muted: true } && Circuit(light)?.LightIsActive != false;

    public static int Percent(LightModule light) => light.Template is Instance local ? local.Percent : 100;

    private static void Mute(LightModule light, bool muted)
    {
        if ((light.Template is Instance { Muted: true }) == muted) return;
        var local = Edit(light);
        local.Muted = muted;
        local.Apply();
    }

    public static void SetAll(Vehicle v, bool on)
    {
        if (v.IsDisposed || !v.IsControllable) return;
        if (v.LightsOn != on) v.ToggleLights();
        foreach (var light in v.Parts.Modules.Get<LightModule>())
        {
            var power = Circuit(light);
            if (power != null) power.LightIsActive = on;
            Mute(light, power == null && !on);
        }
    }

    public static void Toggle(Vehicle v, LightModule light)
    {
        if (!Editable(v,light)) return;
        var power = Circuit(light);
        if (power != null) power.LightIsActive = !power.LightIsActive;
        else Mute(light,On(light));
    }

    public static void SetBrightness(Vehicle v, LightModule light, int percent)
    {
        if (!Editable(v,light)) return;
        var local = Edit(light);
        local.Percent = Math.Clamp(percent,0,500);
        local.Apply();
    }

    public static void SetColor(Vehicle v, LightModule light, float3 rgb)
    {
        if (!Editable(v,light)) return;
        ((Tint)Edit(light).ColorRgb).Set(rgb);
    }

    public static void Reset(Vehicle v, LightModule light)
    {
        if (!Editable(v,light) || light.Template is not Instance local) return;
        local.Percent = 100;
        ((Tint)local.ColorRgb).Set(local.Original.ColorRgb);
        local.Apply();
    }
}
