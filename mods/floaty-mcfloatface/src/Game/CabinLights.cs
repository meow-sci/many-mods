using System;
using System.Reflection;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// The Floaty cabins' light: on or off, brightness and colour, for every vessel carrying a Floaty pod. Main thread.
/// </summary>
/// <remarks>
/// The cabin light is a <c>Light</c> component of the interior part (inherited from the stock
/// <c>CoreIVASpaceA_Prefab_MediumCapsuleA</c>, a point light of intensity 0.05); its two face-fill lights
/// (<c>DisableInIva</c>, for portraits and outside views) are left alone. Each <see cref="LightModule"/> reads its
/// intensity and colour from <see cref="LightModule.Template"/> every frame it draws, and that template data is
/// shared with every stock pod. So instead of editing it, each Floaty interior's room light is pointed at one copy
/// this class owns (<see cref="Apply"/>, every frame, picks up pods that appear), and <see cref="Dispose"/> points
/// them back. Stock pods keep the stock light.
///
/// Stock, the cabin light follows the pod's light switch (the vessel's lights key, powered by the pod), which also
/// drives the pod's floodlights, and a freshly placed pod starts with it off. Here the interior part's
/// <see cref="Part.LightSwitch"/> is cleared, so the cabin light follows only <see cref="On"/>, and the vessel's
/// lights key keeps the floodlights. <see cref="Dispose"/> lets the part find its switch again.
/// </remarks>
internal sealed class CabinLights : IDisposable
{
    /// <summary>The stock light's colour and intensity (CoreIVASpaceAGameData.xml).</summary>
    public static readonly float3 StockColor = new(1.0f, 0.9f, 0.7f);
    public const float StockIntensity = 0.05f;

    /// <summary>Brighter than stock: the stock light leaves the cabin dim from inside and dark through the windows.</summary>
    public const float DefaultIntensity = 0.3f;

    /// <summary>The brightness slider's top end.</summary>
    public const float MaxIntensity = 2.0f;

    private static readonly MethodInfo MemberwiseCloneMethod =
        typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private LightModule.TemplateData? _stock;
    private LightModule.TemplateData? _ours;
    private bool _dirty = true;
    private bool _on = true;
    private float _intensity = DefaultIntensity;
    private float3 _color = StockColor;

    public bool On
    {
        get => _on;
        set { _dirty |= _on != value; _on = value; }
    }

    /// <summary>The point light's intensity, 0 to <see cref="MaxIntensity"/>.</summary>
    public float Intensity
    {
        get => _intensity;
        set
        {
            var clamped = float.IsFinite(value) ? Math.Clamp(value, 0f, MaxIntensity) : DefaultIntensity;
            _dirty |= clamped != _intensity;
            _intensity = clamped;
        }
    }

    public float3 Color
    {
        get => _color;
        set
        {
            var clamped = new float3(Math.Clamp(value.X, 0f, 1f), Math.Clamp(value.Y, 0f, 1f), Math.Clamp(value.Z, 0f, 1f));
            _dirty |= clamped != _color;
            _color = clamped;
        }
    }

    /// <summary>How many Floaty cabin lights follow these settings (the last <see cref="Apply"/>).</summary>
    public int Lights { get; private set; }

    /// <summary>Back to the mod's defaults (on, <see cref="DefaultIntensity"/>, the stock colour).</summary>
    public void Reset()
    {
        On = true;
        Intensity = DefaultIntensity;
        Color = StockColor;
    }

    /// <summary>Points every Floaty interior's light at this class's template data and brings it up to date.</summary>
    public void Apply()
    {
        var count = 0;
        if (Universe.CurrentSystem is { } system)
        {
            var all = system.All.AsSpan();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Vehicle { IsDisposed: false } vehicle)
                    count += Adopt(vehicle);
            }
        }
        Lights = count;
        if (_ours != null && _dirty)
        {
            _ours.Intensity.Value = _on ? _intensity : 0f;
            _ours.ColorRgb.R = _color.X;
            _ours.ColorRgb.G = _color.Y;
            _ours.ColorRgb.B = _color.Z;
            _ours.ColorRgb.OnDataLoad(null!); // recomputes the colour value the light reads
            _dirty = false;
        }
    }

    private int Adopt(Vehicle vehicle)
    {
        var count = 0;
        var parts = vehicle.Parts.Parts;
        for (int p = 0; p < parts.Length; p++)
        {
            var part = parts[p];
            if (!string.Equals(part.Template.Id, CabinLayout.InteriorPartId, StringComparison.Ordinal))
                continue;
            if (part.LightSwitch != null)
            {
                part.LightSwitch = null; // the cabin light follows this class, not the vessel's lights key
                part.Tree?.RenderData.InvalidateMembership();
            }
            foreach (var light in part.Modules.Get<LightModule>())
            {
                if (light.Template.DisableInIva)
                    continue; // a face-fill light
                if (!ReferenceEquals(light.Template, _ours))
                {
                    if (_stock == null)
                    {
                        _stock = light.Template;
                        _ours = Copy(_stock);
                        _dirty = true;
                    }
                    else if (!ReferenceEquals(light.Template, _stock))
                    {
                        continue; // someone else's light data (another mod's): leave it alone
                    }
                    light.Template = _ours!;
                }
                count++;
            }
        }
        return count;
    }

    /// <summary>A copy of the stock light data with its own intensity and colour, so changing them leaves the
    /// stock pods' light alone.</summary>
    private static LightModule.TemplateData Copy(LightModule.TemplateData stock)
    {
        var copy = (LightModule.TemplateData)MemberwiseCloneMethod.Invoke(stock, null)!;
        copy.Intensity = new FloatReference(stock.Intensity.Value);
        copy.ColorRgb = new ColorRgbReference(new float3(stock.ColorRgb.R, stock.ColorRgb.G, stock.ColorRgb.B));
        copy.ColorRgb.OnDataLoad(null!);
        return copy;
    }

    /// <summary>Gives every Floaty cabin its stock light back.</summary>
    public void Dispose()
    {
        if (_ours == null || _stock == null || Universe.CurrentSystem is not { } system)
            return;
        var all = system.All.AsSpan();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is not Vehicle { IsDisposed: false } vehicle)
                continue;
            var parts = vehicle.Parts.Parts;
            for (int p = 0; p < parts.Length; p++)
            {
                var ours = false;
                foreach (var light in parts[p].Modules.Get<LightModule>())
                {
                    if (!ReferenceEquals(light.Template, _ours))
                        continue;
                    light.Template = _stock;
                    ours = true;
                }
                if (ours)
                    parts[p].ResolveLightSwitch();
            }
        }
        _ours = null;
    }
}
