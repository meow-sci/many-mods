using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>The captured motor's native trail material and expansion limits. The trajectory and
/// post-impact release direction are supplied by the site; the stock template is never modified.</summary>
internal readonly record struct TrenchPlumeProfile(string? Template, float Lifetime, float ExpandedRadius,
    float Density, float3 Color, float JetRadius, float ExhaustSpeed)
{
    internal float StockInitialRadius => JetRadius * 1.65f;
    internal bool Valid => Lifetime > 0 && ExpandedRadius > 0 && JetRadius > 0 && ExhaustSpeed > 0;

    internal static TrenchPlumeProfile Read(RocketNozzle nozzle, float jetRadius, float exhaustSpeed)
    {
        var template = nozzle.EffectivePlumeTrail;
        if (template == null)
            foreach (var reaction in nozzle.ReactionPlumes)
                if (reaction.IsDefault && reaction.PlumeTrail is { } fallback)
                {
                    template = fallback;
                    break;
                }
        // Stock DoubleBase motors normally carry a default trail even when their active reaction
        // uses the exhaust renderer. For custom solid nozzles with no trail, use the game asset's
        // DefaultPlumeTrail values rather than the different CLR constructor defaults.
        if (template == null)
            return new("DefaultPlumeTrail", 420f, 400f, 1f, float3.One, jetRadius, exhaustSpeed);
        float lifetime = (float)template.Lifetime.GetSeconds();
        float expanded = (float)(double)template.EndRadius;
        return new(template.Id, Math.Max(.001f, lifetime), Math.Max(.001f, expanded),
            template.DensityMultiplier, template.Color.Value.AsFloat3, jetRadius, exhaustSpeed);
    }
}
