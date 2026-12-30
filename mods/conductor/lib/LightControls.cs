using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;

namespace MeowSci.ConductorLib;

public static class LightControls
{
    private sealed class Ceiling { public int Percent = Brightness.Default; }
    private static readonly ConditionalWeakTable<Vehicle,Ceiling> Masters = new();

    public static int Master(Vehicle v) => Masters.TryGetValue(v,out var limit) ? limit.Percent : Brightness.Default;

    public static void SetMaster(Vehicle v, int percent)
    {
        if (v.IsDisposed || !v.IsControllable) return;
        percent = Math.Clamp(percent,0,Brightness.Maximum);
        if (percent == Master(v)) return;
        Masters.GetOrCreateValue(v).Percent = percent;
        ApplyMaster(v);
    }

    // Update live templates only on edits or a change of vehicle/wiring. Neither the
    // stored individual percentages nor the state of any switch changes here.
    public static void ApplyMaster(Vehicle v)
    {
        if (v.IsDisposed || !v.IsControllable) return;
        int master = Master(v);
        foreach (var light in v.Parts.Modules.Get<LightModule>())
        {
            if (light.Template is Instance local) local.Apply(master);
            else if (master != Brightness.Default) Edit(light).Apply(master);
        }
    }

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
        public int Cap = Brightness.Linked;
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

        public void Apply(int master) => Intensity.Value = Muted ? 0 :
            Original.Intensity.Value * (Brightness.Effective(Cap,master) / 100f);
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

    public static bool? AnyOn(Vehicle v)
    {
        var lights = v.Parts.Modules.Get<LightModule>();
        foreach (var light in lights)
            if (On(light)) return true;
        return lights.Length == 0 ? null : false;
    }

    public static int GetCap(LightModule light) => light.Template is Instance local ? local.Cap : Brightness.Linked;

    private static void Mute(Vehicle v, LightModule light, bool muted)
    {
        if ((light.Template is Instance { Muted: true }) == muted) return;
        var local = Edit(light);
        local.Muted = muted;
        local.Apply(Master(v));
    }

    public static void SetAll(Vehicle v, bool on)
    {
        if (v.IsDisposed || !v.IsControllable) return;
        if (v.LightsOn != on) v.ToggleLights();
        foreach (var light in v.Parts.Modules.Get<LightModule>())
        {
            var power = Circuit(light);
            if (power != null) power.LightIsActive = on;
            Mute(v,light, power == null && !on);
        }
    }

    public static void Toggle(Vehicle v, LightModule light)
    {
        if (!Editable(v,light)) return;
        var power = Circuit(light);
        if (power != null) power.LightIsActive = !power.LightIsActive;
        else Mute(v,light,On(light));
    }

    public static void SetCap(Vehicle v, LightModule light, int cap)
    {
        if (!Editable(v,light)) return;
        var local = Edit(light);
        int master = Master(v);
        local.Cap = cap == Brightness.Linked ? cap : Math.Clamp(cap,0,master);
        local.Apply(master);
    }

    public static void SetColor(Vehicle v, LightModule light, float3 rgb)
    {
        if (!Editable(v,light)) return;
        ((Tint)Edit(light).ColorRgb).Set(rgb);
    }

    public static void Reset(Vehicle v, LightModule light)
    {
        if (!Editable(v,light) || light.Template is not Instance local) return;
        local.Cap = Brightness.Linked;
        ((Tint)local.ColorRgb).Set(local.Original.ColorRgb);
        local.Apply(Master(v));
    }
}
