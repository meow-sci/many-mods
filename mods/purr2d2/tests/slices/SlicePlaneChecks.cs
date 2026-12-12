using Purr2D2.Cutting;
using Purr2D2.Slicing.Planes;
using static SliceCutOracle;

/// <summary>The cut has to follow the blade.</summary>
internal static class SlicePlaneChecks
{
    internal static void Run()
    {
        var random = new Random(11);
        for (int i = 0; i < 200; i++)
        {
            CutPoint Vector() => new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5);
            CutPoint anchor = Vector() * 20, blade = Vector(), motion = Vector();
            // A straight swing: the plane holds the point, the blade and the movement, whichever method is chosen.
            var flat = new SliceRibbonMotion(anchor - blade - motion * .4, anchor + blade - motion * .4, anchor - blade + motion * .6, anchor + blade + motion * .6, .4, .5);
            foreach (string strategy in new[] { SlicePlaneStrategies.Blade, SlicePlaneStrategies.SweepFit, "anything else" })
            {
                var plane = Select(strategy, anchor, blade, motion, flat); Unit(plane);
                Require(Math.Abs(plane.Distance(anchor)) < 1e-9, "the cut goes through the point that was hit");
                Require(Math.Abs(CutPoint.Dot(plane.Normal, blade.Normalized)) < 1e-9 && Math.Abs(CutPoint.Dot(plane.Normal, motion.Normalized)) < 1e-7, $"{strategy}: the cut holds the blade and its movement");
            }
            // A swing that turns: the blade method follows the moment of contact, the fit the whole swing.
            CutPoint turn = motion + CutPoint.Cross(blade, motion) * .3;
            var curved = new SliceRibbonMotion(anchor - blade - motion, anchor + blade - motion, anchor - blade + turn, anchor + blade + turn, .5, .5);
            var exact = Select(SlicePlaneStrategies.Blade, anchor, blade, motion, curved); var fit = Select(SlicePlaneStrategies.SweepFit, anchor, blade, motion, curved);
            Require(Math.Abs(CutPoint.Dot(exact.Normal, motion.Normalized)) < 1e-9, "the blade method ignores the rest of the swing");
            Require(Math.Abs(CutPoint.Dot(fit.Normal, blade.Normalized)) < 1e-9 && CutPoint.Dot(fit.Normal, exact.Normal) > .8, "the fit keeps the blade in the cut and the same side up");
            Require(Residual(fit, curved) <= Residual(exact, curved) + 1e-9, "the fit is at least as close to the whole swing");
        }
        // Whatever is missing, there is one plane along whatever is known.
        var up = new CutPoint(0, 1, 0); var none = default(CutPoint); var bad = new CutPoint(double.NaN, 0, 0);
        foreach (string strategy in new[] { SlicePlaneStrategies.Blade, SlicePlaneStrategies.SweepFit })
            foreach (var blade in new[] { up, none, bad })
                foreach (var motion in new[] { none, up, up * 1e-9, bad, new CutPoint(1, 0, 0) })
                {
                    var plane = Select(strategy, new(1, 2, 3), blade, motion, null); Unit(plane); Require(Math.Abs(plane.Distance(new(1, 2, 3))) < 1e-9, "a still blade cuts where it is");
                    if (blade == up) Require(Math.Abs(plane.Normal.Y) < 1e-9, "a still blade cuts along itself");
                }
        Console.WriteLine("PASS: cut planes contain the hit, the blade and its movement; there is always one plane");

        static void Unit(SlicePlane plane) => Require(Math.Abs(plane.Normal.Length - 1) < 1e-9 && double.IsFinite(plane.Offset), "planes have a unit normal");
        static double Residual(SlicePlane plane, SliceRibbonMotion swing) { var samples = swing.ToSamples(); return Enumerable.Range(0, 9).Sum(i => plane.Distance(samples.At(i)) * plane.Distance(samples.At(i))); }
        static SlicePlane Select(string strategy, CutPoint anchor, CutPoint blade, CutPoint motion, SliceRibbonMotion? ribbon) => SlicePlaneStrategies.Select(new(strategy, "Test", "Part", anchor, blade, motion, ribbon));
    }
}
