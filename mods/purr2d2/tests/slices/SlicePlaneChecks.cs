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
            var plane = CutPlane.Through(anchor, blade, motion); Unit(plane);
            Require(Math.Abs(plane.Distance(anchor)) < 1e-9, "the cut goes through the point that was hit");
            Require(Math.Abs(CutPoint.Dot(plane.Normal, blade.Normalized)) < 1e-9 && Math.Abs(CutPoint.Dot(plane.Normal, motion.Normalized)) < 1e-7, "the cut holds the blade and its movement");
        }
        // Whatever is missing, there is one plane along whatever is known.
        var up = new CutPoint(0, 1, 0); var none = default(CutPoint); var bad = new CutPoint(double.NaN, 0, 0);
        foreach (var blade in new[] { up, none, bad })
            foreach (var motion in new[] { none, up, up * 1e-9, bad, new CutPoint(1, 0, 0) })
            {
                var plane = CutPlane.Through(new(1, 2, 3), blade, motion); Unit(plane);
                Require(Math.Abs(plane.Distance(new(1, 2, 3))) < 1e-9, "a still blade cuts where it is");
                if (blade == up) Require(Math.Abs(plane.Normal.Y) < 1e-9, "a still blade cuts along itself");
            }
        Console.WriteLine("PASS: cut planes contain the hit, the blade and its movement; there is always one plane");

        static void Unit(SlicePlane plane) => Require(Math.Abs(plane.Normal.Length - 1) < 1e-9 && double.IsFinite(plane.Offset), "planes have a unit normal");
    }
}
