using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class FlameTrenchTests
{
    public static void Trench_intercepts_only_rays_entering_the_pad_opening()
    {
        var trench = new FlameTrench(ModFiles.Layout);
        Check.That(trench.Intercept(new Vector3(0, 0, 9), -Vector3.UnitZ, .8f, out var centre), "centre jet hits deflector");
        Check.That(centre.Weight > .9f && Math.Abs(centre.X) < .01f, "near vertical jet has high coverage");
        Check.That(trench.Intercept(new Vector3(5, 0, 9), -Vector3.UnitZ, .8f, out var edge), "edge jet partly enters the opening");
        Check.That(edge.Weight < centre.Weight && edge.Weight > .3f, "opening edge contributes a fraction");
        Check.That(!trench.Intercept(new Vector3(8, 0, 9), -Vector3.UnitZ, .8f, out _), "jet strikes deck outside opening");
        Check.That(!trench.Intercept(new Vector3(-340, -20, 9), -Vector3.UnitZ, .8f, out _), "VAB is not the flame trench");
        Check.That(!trench.Intercept(new Vector3(0, 0, 9), Vector3.UnitZ, .8f, out _), "ascending exhaust misses");
        Check.That(!trench.Intercept(new Vector3(0, 0, 9), Vector3.UnitX, .8f, out _), "horizontal exhaust misses");
        Check.That(trench.Intercept(new Vector3(-1, 0, 9), Vector3.Normalize(new Vector3(.5f, 0, -1)), .8f, out _), "an angled jet striking the slope is accepted");
        Check.That(!trench.Intercept(new Vector3(float.NaN, 0, 9), -Vector3.UnitZ, .8f, out _), "invalid nozzle positions are refused");
        Check.That(!trench.Intercept(new Vector3(0, 0, 9), -Vector3.UnitZ, float.NaN, out _), "invalid nozzle radii are refused");
        Check.That(!trench.Intercept(new Vector3(0, 0, 9), -Vector3.UnitZ, -.8f, out _), "negative nozzle radius is refused");
        Check.That(trench.Intercept(new Vector3(0, 0, 108), -Vector3.UnitZ, .8f, out var distant), "departing jet still feeds the pad at 100 m above deck");
        Check.That(distant.Weight > .35f && distant.Weight < centre.Weight * .7f, "coverage falls gradually with altitude");
        Check.That(trench.Intercept(new Vector3(0, 0, 158), -Vector3.UnitZ, .8f, out var high), "the widened jet still partly feeds at 150 m above deck");
        Check.That(high.Weight > 0 && high.Weight < distant.Weight * .25f, "high exhaust contributes only a small fraction");
        Check.That(!trench.Intercept(new Vector3(0, 0, 179), -Vector3.UnitZ, .8f, out _), "exhaust beyond reach no longer feeds the pad");
        Check.That(!trench.Intercept(new Vector3(25, 0, 108), -Vector3.UnitZ, .8f, out _), "a high offsite jet still misses the pad");
        Check.That(!trench.Intercept(new Vector3(0, 0, 108), Vector3.Normalize(new Vector3(.3f, 0, -1)), .8f, out _), "a tilted jet whose cone misses the opening is rejected");
    }

    public static void Trench_floor_follows_the_actual_deflector_and_east_mouth()
    {
        var trench = new FlameTrench(ModFiles.Layout);
        Check.Near(5.5, trench.Floor(-5.5f), 1e-4, "deflector crest");
        Check.Near(.78, trench.Floor(6), 1e-4, "deflector tangent");
        Check.Near(.78, trench.Floor(10), 1e-4, "deflector run-out");
        Check.Near(0, trench.Floor(14), 1e-4, "brick floor");
        Check.Near(4.98, trench.HalfWidth, 1e-4, "clear wall to wall / 2");
        Check.Near(78, trench.Mouth, 1e-4, "east end");
        for (float x = -5.5f; x < 6; x += .1f)
            Check.That(trench.Floor(x + .1f) <= trench.Floor(x) + 1e-5f, "the slope descends eastwards");
    }
    public static void Trench_flow_starts_locally_reaches_the_mouth_and_drains_after_shutdown()
    {
        var trench = new FlameTrench(ModFiles.Layout);
        var flow = new TrenchFlow();
        var burning = new TrenchFlowSample(1, 0, 1);
        flow.Advance(.05f, burning);
        Check.That(flow.AtDistance(0) == burning && flow.AtDistance(trench.Mouth).Strength == 0, "ignition enters beneath deck first");
        for (int n = 0; n < 9; n++) flow.Advance(.05f, burning);
        Check.That(flow.AtDistance(30) == burning && flow.AtDistance(trench.Mouth).Strength == 0, "front reaches the channel before the exit");
        for (int n = 0; n < 12; n++) flow.Advance(.05f, burning);
        Check.That(flow.AtDistance(trench.Mouth) == burning, "front has reached the mouth");
        flow.Advance(0, default);
        Check.That(flow.AtDistance(0) == burning && flow.AtDistance(trench.Mouth) == burning, "pause preserves the front");
        for (int n = 0; n < 10; n++) flow.Advance(.05f, default);
        Check.That(flow.AtDistance(0).Strength == 0 && flow.AtDistance(trench.Mouth) == burning, "the exit keeps receiving in-flight material after shutdown");
        for (int n = 0; n < 12; n++) flow.Advance(.05f, default);
        Check.That(flow.AtDistance(trench.Mouth).Strength == 0, "the channel has emptied");
        flow.Advance(.1f, burning);
        flow.Clear();
        Check.That(flow.AtDistance(0).Strength == 0 && flow.AtDistance(trench.Mouth).Strength == 0, "world and preference resets empty the history");
    }
}
