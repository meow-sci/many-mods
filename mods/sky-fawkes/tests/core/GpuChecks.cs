using System.Numerics;
using SkyFawkes.Geometry;
using SkyFawkes.Gpu;
using SkyFawkes.Physics;
using SkyFawkes.Settings;

namespace SkyFawkes.CoreChecks;

/// <summary>Checks for src/Core/Gpu: the sizes and places of the boxes of gas, when they are solved, and what the
/// heating and the lights know of a craft's shape.</summary>
public static class GpuChecks
{
    public static void Run(CheckRunner checks)
    {
        checks.Group("detail: one craft's box", () => Wanted(checks));
        checks.Group("detail: all boxes within the budget", () => Plan(checks));
        checks.Group("gas box: where it lies", () => Placement(checks));
        checks.Group("gas box: turned without solving", () => Turned(checks));
        checks.Group("gas box: the gas of a tumbling craft", () => Tumbling(checks));
        checks.Group("a craft that turns: the pace of its gas", () => Pace(checks));
        checks.Group("solve clock: settling", () => Settling(checks));
        checks.Group("solve clock: what stirs it", () => Stirring(checks));
        checks.Group("craft shape", () => Shape(checks));
        checks.Group("plasma frame", () => Frame(checks));
        checks.Group("far away: brighter and longer", () => Far(checks));
    }

    private static void Far(CheckRunner checks)
    {
        const float start = LookSettings.DefaultFarStart * FarLook.StartRadii;
        checks.Check(FarLook.Boost(0.5f * start, start, 1f) < 1.02f, "nothing changes nearer than the start");
        checks.Check(FarLook.Boost(1000f, start, 0f) == 1f && FarLook.Glare(1f, 1080f, 1f) == 0f, "off at strength 0: no boost and no glare");
        bool rises = true, smooth = true;
        for (float d = 1f; d < 5000f; d *= 1.02f)
        {
            float a = FarLook.Boost(d, start, 1f), b = FarLook.Boost(1.02f * d, start, 1f);
            rises &= b >= a;
            smooth &= b <= 1.02f * a;
        }

        checks.Check(rises, "it rises with distance");
        checks.Check(smooth, "and never faster than the distance, so nothing jumps");
        checks.Check(FarLook.Boost(1e9f, 5f, 2f) == FarLook.MostBoost && FarLook.Boost(float.NaN, start, 1f) == 1f, "it has a limit, and no distance is no boost");
        checks.Check(FarLook.Presence(DetailPlanner.LeastPixels, DetailPlanner.LeastPixels) == 0f && FarLook.Presence(1f, DetailPlanner.LeastPixels) == 1f,
            "a craft has faded out before its box is taken away");
        checks.Check(MathF.Abs(FarLook.Distance(10f, 1080f) - FarLook.Distance(20f, 2160f)) < 1e-3f, "the window's resolution does not matter");
    }

    // ---------------------------------------------------------------------------------------------------------
    // DetailPlanner

    private static void Wanted(CheckRunner checks)
    {
        int[] tiers = DetailPlanner.Tiers.ToArray();
        checks.Check(tiers.Length > 0 && tiers[0] > 0 && tiers.Zip(tiers.Skip(1)).All(p => p.First < p.Second), "the sizes grow");
        // The solver halves a box for its coarser grids and groups cells by eight.
        checks.Check(tiers.All(t => t % 16 == 0), "every size is a multiple of 16 cells");

        bool capped = true, grows = true, same = true;
        foreach (int most in tiers)
        {
            int before = 0;
            for (float pixels = DetailPlanner.LeastPixels; pixels < 4000f; pixels *= 1.03f)
            {
                int cells = DetailPlanner.Wanted(pixels, 0, most, 1f);
                capped &= cells <= most && tiers.Contains(cells);
                grows &= cells >= before;
                same &= cells == (pixels >= DetailPlanner.StreakPixels ? most : tiers[0]);
                before = cells;
            }
        }

        checks.Check(same, "a craft that can be made out has the largest box allowed at every distance, a streak the smallest");
        checks.Check(capped, "never above the quality's largest, always one of the sizes");
        checks.Check(grows, "a craft larger on the screen never gets a smaller box");

        checks.Check(DetailPlanner.Wanted(0.99f * DetailPlanner.LeastPixels, 0, 128, 1f) == 0 && DetailPlanner.Wanted(0f, 96, 128, 4f) == 0 && DetailPlanner.Wanted(-5f, 0, 128, 1f) == 0
                     && DetailPlanner.Wanted(float.NaN, 64, 128, 1f) == 0, "below the threshold, or no size at all: nothing, even with a box now");
        // The march: a step a cell while a cell covers a pixel of the half-resolution picture, then a step a pixel.
        checks.Check(DetailPlanner.Stride(24f, 115f) == 1f && DetailPlanner.Stride(24f, 48f) == 1f, "a near craft is marched by the cell: nothing changes there");
        checks.Check(MathF.Abs(DetailPlanner.Stride(24f, 33f) - 48f / 33f) < 1e-5f && MathF.Abs(DetailPlanner.Stride(24f, 10f) - 4.8f) < 1e-5f,
            "a craft of 33 pixels with 24 cells in them: 1.45 cells a step; of 10 pixels: 4.8");
        checks.Check(DetailPlanner.Stride(24f, 0.5f) == DetailPlanner.MostStride && DetailPlanner.Stride(24f, 0f) == DetailPlanner.MostStride
                     && DetailPlanner.Stride(1f, 40f) == 1f, "never under one step's length, never over the longest");
        // The copies of the field a far craft is drawn from: each alone once its cells are no larger than a pixel of the march.
        checks.Check(DetailPlanner.Copies(1f) == default && DetailPlanner.Copies(48f / 33f) == default && DetailPlanner.Copies(1.8f) == default,
            "a near craft and one of 33 pixels are drawn from the field itself");
        checks.Check(DetailPlanner.Copies(2f) == new System.Numerics.Vector2(1f, 0f) && DetailPlanner.Copies(3.6f) == new System.Numerics.Vector2(1f, 0f)
                     && DetailPlanner.Copies(4f) == new System.Numerics.Vector2(1f, 1f) && DetailPlanner.Copies(DetailPlanner.MostStride) == new System.Numerics.Vector2(1f, 1f),
            "two cells a pixel: the half-size copy alone; four and more: the quarter-size one");
        bool smooth = true;
        for (float s = 1f; s < 8f; s += 0.01f)
        {
            System.Numerics.Vector2 a = DetailPlanner.Copies(s), b = DetailPlanner.Copies(s + 0.01f);
            smooth &= b.X >= a.X && b.Y >= a.Y && b.X - a.X < 0.12f && b.Y - a.Y < 0.06f && a.Y <= a.X;
        }

        bool even = true, short_ = true;
        for (float s = 1f; s <= 8f; s += 0.05f)
        {
            float step = DetailPlanner.Step(1.2f, s, DetailPlanner.Copies(s));
            even &= s > 3.6f || MathF.Abs(step - 1.2f * s) < 0.02f;
            short_ &= (s < 4f || s > 5f || step == 4f) && step <= 1.2f * s + 0.001f && MathF.Abs(step - DetailPlanner.Step(1.2f, s + 0.01f, DetailPlanner.Copies(s + 0.01f))) < 0.05f;
        }

        checks.Check(even, "the step is the quality's, a pixel of the march long, up to where the quarter-size copy comes in");
        checks.Check(short_ && DetailPlanner.Step(1.6f, 4.8f, DetailPlanner.Copies(4.8f)) == 4f && DetailPlanner.Step(1f, 1f, default) == 1f,
            "and never longer than a cell of that copy once it is read alone, while the craft is large enough to show a pattern");
        checks.Check(MathF.Abs(DetailPlanner.Step(1.2f, 8f, DetailPlanner.Copies(8f)) - 9.6f) < 1e-4f && DetailPlanner.Step(1.2f, 6.5f, DetailPlanner.Copies(6.5f)) is > 4f and < 7.8f,
            "a craft of a few pixels has the full step again");
        checks.Check(smooth, "a copy comes in by degrees as the craft gets smaller, never at one distance, the quarter never before the half");
        checks.Check(DetailPlanner.Wanted(DetailPlanner.LeastPixels, 0, 128, 1f) == 32, "at the threshold the smallest box");
        checks.Check(DetailPlanner.Wanted(float.PositiveInfinity, 0, 96, 1f) == 96, "an endless size gets the largest allowed");
        checks.Check(DetailPlanner.Wanted(10f, 0, 96, 1f) == 96 && DetailPlanner.Wanted(115f, 0, 96, 1f) == 96 && DetailPlanner.Wanted(900f, 32, 96, 1f) == 96,
            "near, medium and far have the same box");

        checks.Check(DetailPlanner.Wanted(50f, 0, 128, 1f) == 128 && DetailPlanner.Wanted(50f, 0, 128, 0.5f) == 64 && DetailPlanner.Wanted(50f, 0, 128, 0.25f) == 32
                     && DetailPlanner.Wanted(50f, 0, 96, 4f) == 96, "detail scales the cells of the full box, up to the quality's largest");

        float streak = DetailPlanner.StreakPixels;
        checks.Check(DetailPlanner.Wanted(0.99f * streak, 96, 96, 1f) == 32 && DetailPlanner.Wanted(1.01f * streak, 96, 96, 1f) == 96
                     && DetailPlanner.Wanted(1.01f * streak, 32, 96, 1f) == 32 && DetailPlanner.Wanted(1.01f * streak * DetailPlanner.Reluctance, 32, 96, 1f) == 96,
            "a streak gets the full box back only once it is clearly a craft again");
        checks.Check(DetailPlanner.Wanted(59f, 128, 96, 1f) == 96, "a box above the quality's largest is not kept");
        bool calm = true;
        for (float pixels = 1f; pixels < 400f; pixels *= 1.02f)
        {
            // Whatever box a size of 10% more or less left behind, the answer at this size is then kept.
            int now = DetailPlanner.Wanted(pixels, 0, 128, 1f);
            int wobbled = DetailPlanner.Wanted(pixels * 1.1f, now, 128, 1f);
            calm &= DetailPlanner.Wanted(pixels, wobbled, 128, 1f) == wobbled && DetailPlanner.Wanted(pixels * 1.1f, wobbled, 128, 1f) == wobbled;
        }

        checks.Check(calm, "a size that wobbles by 10% does not make the box switch back and forth");

        checks.Check(DetailPlanner.Below(128) == 96 && DetailPlanner.Below(48) == 32 && DetailPlanner.Below(32) == 32 && DetailPlanner.Below(0) == 32,
            "the next smaller size, down to the smallest");
        checks.Check(DetailPlanner.Cost(DetailPlanner.UnitCells) == 1f && MathF.Abs(DetailPlanner.Cost(128) - 3.1605f) < 1e-3f
                     && DetailPlanner.Cost(32) < 0.0124f, "the cost goes with the fourth power of the cells");
        bool pace = true;
        foreach (int t in tiers) pace &= MathF.Abs(DetailPlanner.StepsPerFrame(t) / t - DetailPlanner.StepsPerFrame(96) / 96f) < 1e-6f;
        checks.Check(pace && DetailPlanner.StepsPerFrame(96) == 6f, "the gas crosses every box in the same time");
    }

    private static void Plan(CheckRunner checks)
    {
        QualityProfile medium = QualityProfile.For(PlasmaQuality.Medium);
        checks.Check(Cells(medium, 1f).Length == 0, "no craft, no boxes");
        checks.Check(Cells(medium, 1f, 0.1f, float.NaN, 0f).All(c => c == 0), "craft too small to see get nothing");

        // Medium has a budget of two 96-cell boxes.
        checks.Check(Cells(medium, 1f, 500f, 500f).SequenceEqual([96, 96]), "two large craft fit Medium's budget");
        int[] three = Cells(medium, 1f, 200f, 400f, 300f);
        checks.Check(three.SequenceEqual([32, 96, 96]), $"the largest on the screen are served first, whatever the order ({string.Join(", ", three)})");
        // Every craft asks for the full box, near or far: the two largest on the screen take the budget.
        checks.Check(Cells(medium, 1f, 500f, 70f, 499f, 69f).SequenceEqual([96, 32, 96, 32]), "with the budget gone the others get the smallest box, not none");
        QualityProfile tight = medium with { Budget = 1.5f };
        checks.Check(Cells(tight, 1f, 500f, 400f, 300f).SequenceEqual([96, 64, 64]), "a box that does not fit steps down to one that does");

        QualityProfile broke = medium with { Budget = 0f };
        checks.Check(Cells(broke, 1f, 10f, 500f, 400f).SequenceEqual([32, 96, 32]), "the largest craft always gets its box, whatever the budget");

        var random = new Random(42);
        bool within = true, ordered = true, sorted = true, seen = true;
        foreach (PlasmaQuality q in new[] { PlasmaQuality.Low, PlasmaQuality.Medium, PlasmaQuality.High })
        {
            QualityProfile quality = QualityProfile.For(q);
            for (int round = 0; round < 400; round++)
            {
                int count = random.Next(1, 90);
                var requests = new DetailRequest[count];
                var order = new int[count];
                for (int i = 0; i < count; i++) requests[i].Pixels = MathF.Pow(10f, random.NextSingle() * 4f - 1f);
                DetailPlanner.Plan(requests, order, quality, 1f);
                float beyond = 0f;
                int boxes = 0, before = int.MaxValue;
                for (int k = 0; k < count; k++)
                {
                    DetailRequest r = requests[order[k]];
                    sorted &= k == 0 || requests[order[k - 1]].Pixels >= r.Pixels;
                    seen &= r.Cells > 0 == (r.Pixels >= DetailPlanner.LeastPixels && k < DetailPlanner.MaxCraft);
                    ordered &= r.Cells <= before;
                    before = r.Cells;
                    if (r.Cells > 0) boxes++;
                    if (r.Cells > DetailPlanner.Tiers[0]) beyond += DetailPlanner.Cost(r.Cells);
                }

                within &= beyond <= quality.Budget + 1e-4f && order.Order().SequenceEqual(Enumerable.Range(0, count)) && boxes <= DetailPlanner.MaxCraft;
            }
        }

        checks.Check(within, "1200 random scenes: all boxes above the smallest size fit the budget");
        checks.Check(sorted, "the order lists every craft once, largest on the screen first");
        checks.Check(ordered, "a smaller craft never gets a larger box when none has one yet");
        checks.Check(seen, $"every craft that shows has a box, up to {DetailPlanner.MaxCraft}");

        var many = new float[100];
        for (int i = 0; i < many.Length; i++) many[i] = 5f + i;
        int[] crowd = Cells(medium, 1f, many);
        checks.Check(crowd.Take(36).All(c => c == 0) && crowd.Skip(36).All(c => c > 0), "of 100 craft the 64 largest on the screen get a box");

        // The plan of one frame is the next one's start: nothing may change then.
        var kept = new DetailRequest[5];
        var scratch = new int[5];
        float[] sizes = [300f, 120f, 80f, 61f, 20f];
        for (int i = 0; i < 5; i++) kept[i].Pixels = sizes[i];
        DetailPlanner.Plan(kept, scratch, medium, 1f);
        int[] first = [.. kept.Select(r => r.Cells)];
        bool steady = true;
        for (int round = 0; round < 10; round++)
        {
            for (int i = 0; i < 5; i++) kept[i].Current = kept[i].Cells;
            DetailPlanner.Plan(kept, scratch, medium, 1f);
            steady &= kept.Select(r => r.Cells).SequenceEqual(first);
        }

        checks.Check(steady, $"the same scene keeps its boxes from frame to frame ({string.Join(", ", first)})");

        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) DetailPlanner.Plan(kept, scratch, medium, 1f);
        checks.Check(GC.GetAllocatedBytesForCurrentThread() - bytes == 0, "planning allocates nothing");
    }

    private static int[] Cells(in QualityProfile quality, float detail, params float[] pixels)
    {
        var requests = new DetailRequest[pixels.Length];
        for (int i = 0; i < pixels.Length; i++) requests[i].Pixels = pixels[i];
        DetailPlanner.Plan(requests, new int[pixels.Length], quality, detail);
        return [.. requests.Select(r => r.Cells)];
    }

    // ---------------------------------------------------------------------------------------------------------
    // GasPlacement

    private static void Placement(CheckRunner checks)
    {
        var random = new Random(7);
        float worstAxes = 0f, worstTrip = 0f, worstBack = 0f, leastSide = float.MaxValue, leastAhead = float.MaxValue, leastBehind = float.MaxValue;
        bool handed = true, downstream = true, tight = true;
        for (int i = 0; i < 3000; i++)
        {
            Vector3 centre = 20f * Direction(random), flow = Direction(random);
            var half = new Vector3(Size(random), Size(random), Size(random));
            int cells = DetailPlanner.Tiers[random.Next(DetailPlanner.Tiers.Length)];
            GasPlacement box = GasPlacement.Around(centre, half, flow, cells);
            worstAxes = MathF.Max(worstAxes, MathF.Max(MathF.Abs(box.AxisX.Length() - 1f), MathF.Max(MathF.Abs(box.AxisY.Length() - 1f),
                MathF.Max(MathF.Abs(Vector3.Dot(box.AxisX, box.AxisY)), MathF.Abs(box.Flow.Length() - 1f)))));
            handed &= Vector3.Dot(Vector3.Cross(box.AxisX, box.AxisY), box.Flow) > 0.9999f;
            downstream &= Vector3.Dot(box.Flow, flow) > 0.9999f;

            // Every corner of the craft, in cells.
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = centre + half * new Vector3((c & 1) * 2 - 1, (c & 2) - 1, (c & 4) / 2 - 1);
                Vector3 p = ToCells(box, corner);
                (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
                Vector3 back = box.Origin + (box.AxisX * p.X + box.AxisY * p.Y + box.Flow * p.Z) * box.CellSize;
                worstTrip = MathF.Max(worstTrip, Vector3.Distance(back, corner) / (1f + centre.Length() + half.Length()));
            }

            float across = 0.5f * MathF.Max(high.X - low.X, high.Y - low.Y), along = high.Z - low.Z;
            leastSide = MathF.Min(leastSide, MathF.Min(MathF.Min(low.X, low.Y), cells - MathF.Max(high.X, high.Y)) / across);
            leastAhead = MathF.Min(leastAhead, (low.Z - GasPlacement.AheadCells) / across);
            leastBehind = MathF.Min(leastBehind, (box.Length - high.Z) / along);
            worstBack = MathF.Max(worstBack, MathF.Abs(box.BackStation - high.Z));
            // No larger than one of the two rules asks for.
            float width = cells / (2f * across), room = box.Length / (GasPlacement.AheadOverCraft * across + 1.5f * along);
            tight &= MathF.Abs(width - 0.5f * GasPlacement.WidthOverCraft) < 1e-2f || MathF.Abs(room - 1f) < 1e-2f;
        }

        checks.Check(worstAxes < 1e-5f && handed, $"the axes are orthonormal and right-handed (worst {worstAxes:E1})");
        checks.Check(downstream, "+z runs downstream");
        checks.Check(worstTrip < 1e-5f, $"the rows turn a point into cells and the axes turn it back (worst {worstTrip:E1})");
        float side = GasPlacement.WidthOverCraft - 2f;
        checks.Check(leastSide > 0.5f * side - 1e-2f, $"beside the craft {0.5f * side:F2} of its half-width stays free for the shock (least {leastSide:F3})");
        checks.Check(leastAhead > GasPlacement.AheadOverCraft - 1e-2f, $"ahead of it {GasPlacement.AheadOverCraft} and 4 cells (least {leastAhead:F3})");
        checks.Check(leastBehind > 0.3f, $"the craft's back is inside, with wake behind it (least {leastBehind:F2} of its length)");
        checks.Check(worstBack < 2e-3f * 128, $"the back station is where the craft ends, in cells (worst {worstBack:E1})");
        checks.Check(tight, "and the cells are no larger than that needs");

        GasPlacement capsule = GasPlacement.Around(Vector3.Zero, new Vector3(2f, 2f, 1f), Vector3.UnitZ, 64);
        checks.Check(capsule.Length == 128 && capsule.Cells == 64, "a box is twice as long as it is wide");
        GasPlacement finer = GasPlacement.Around(Vector3.Zero, new Vector3(2f, 2f, 1f), Vector3.UnitZ, 128);
        checks.Near(finer.CellSize, capsule.CellSize / 2, 1e-6, "twice the cells are half the size");
        checks.Check(Vector3.Distance(GasPlacement.Around(new Vector3(3, 4, 5), new Vector3(2f, 2f, 1f), Vector3.UnitZ, 64).Origin - capsule.Origin, new Vector3(3, 4, 5)) < 1e-5f,
            "the box moves with the craft's middle");

        GasPlacement nothing = GasPlacement.Around(Vector3.Zero, Vector3.Zero, Vector3.Zero, 32);
        checks.Check(nothing.CellSize > 0f && Finite(nothing.Origin) && Finite(nothing.Flow) && float.IsFinite(nothing.BackStation) && Finite(ToCells(nothing, Vector3.One)),
            "a craft without size or airflow still gives a finite box");
        checks.Check(GasPlacement.Reach(new Vector3(-0.6f, 0f, 0.8f), new Vector3(1f, 9f, 2f)) == 0.6f + 1.6f, "reach counts both ways of an axis alike");
    }

    private static void Turned(CheckRunner checks)
    {
        var random = new Random(8);
        bool kept = true, middle = true, inside = true, followed = true;
        for (int i = 0; i < 1000; i++)
        {
            Vector3 centre = 5f * Direction(random), flow = Direction(random);
            var half = new Vector3(Size(random), Size(random), Size(random));
            GasPlacement box = GasPlacement.Around(centre, half, flow, 64);
            // As far as the clock lets the airflow turn without solving. The renderer passes the middle last solved for.
            Vector3 turned = Vector3.Normalize(flow + Direction(random) * SolveClock.LeastTurn);
            GasPlacement now = box.Turned(centre, turned);
            kept &= now.Cells == box.Cells && now.CellSize == box.CellSize && MathF.Abs(now.BackStation - box.BackStation) < 1e-3f;
            followed &= Vector3.Dot(now.Flow, turned) > 0.99999f && Vector3.Dot(Vector3.Cross(now.AxisX, now.AxisY), now.Flow) > 0.9999f;
            middle &= Vector3.Distance(ToCells(now, centre), ToCells(box, centre)) < 2e-2f;
            for (int c = 0; c < 8; c++)
            {
                Vector3 p = ToCells(now, centre + half * new Vector3((c & 1) * 2 - 1, (c & 2) - 1, (c & 4) / 2 - 1));
                inside &= p.X > 2f && p.Y > 2f && p.Z > 2f && p.X < now.Cells - 2f && p.Y < now.Cells - 2f && p.Z < now.Length;
            }
        }

        checks.Check(kept, "cells, cell size and back station stay");
        checks.Check(followed, "the axes follow the airflow, right-handed");
        checks.Check(middle, "the craft's middle stays in its cell");
        checks.Check(inside, "the craft is still inside");

        GasPlacement start = GasPlacement.Around(Vector3.Zero, new Vector3(2f, 1f, 3f), Vector3.UnitX, 96), drift = start;
        for (int i = 0; i < 1000; i++) drift = drift.Turned(Vector3.Zero, Vector3.UnitX);
        checks.Check(Vector3.Distance(drift.Origin, start.Origin) < 1e-2f * start.CellSize * 96 && drift.CellSize == start.CellSize, "a thousand frames of it do not make the box drift");
    }

    // ---------------------------------------------------------------------------------------------------------
    // GasTurn

    /// <summary>A craft of 3 x 3 x 16 m tumbles, its box following the airflow as the renderer has it, 60 times a second.</summary>
    private static void Tumbling(CheckRunner checks)
    {
        var random = new Random(9);
        Vector3 half = new(1.5f, 1.5f, 8f), centre = new(1f, -2f, 3f), air = Vector3.Normalize(new Vector3(0.3f, 0.2f, -1f));
        float worstHull = 0f, worstAir = 0f, worstRoll = 0f, worstTurned = 0f, most = 0f, agree = 0f;
        for (int run = 0; run < 20; run++)
        {
            Vector3 axis = Direction(random);
            Quaternion attitude = Quaternion.Normalize(new Quaternion(Direction(random), random.NextSingle()));
            Quaternion spin = Quaternion.CreateFromAxisAngle(axis, 2.8f / 60f);
            GasPlacement before = GasPlacement.Around(centre, half, Vector3.Transform(air, Quaternion.Conjugate(attitude)), 96);
            for (int frame = 0; frame < 600; frame++)
            {
                Quaternion next = Quaternion.Normalize(spin * attitude);
                GasPlacement now = GasPlacement.Around(centre, half, Vector3.Transform(air, Quaternion.Conjugate(next)), 96, in before);
                GasTurn turn = GasTurn.Between(in before, in now, centre);
                most = MathF.Max(most, GasTurn.Shift(in before, in now, centre, half));

                Vector3 cell = new(random.NextSingle() * 96f, random.NextSingle() * 96f, random.NextSingle() * 192f);
                Vector3 place = now.Origin + (now.AxisX * cell.X + now.AxisY * cell.Y + now.Flow * cell.Z) * now.CellSize;
                worstHull = MathF.Max(worstHull, Vector3.Distance(turn.From(cell, 96, 1f), before.ToCells(place)));

                // What stays with the airflow keeps its distance to the craft's middle along the axes of the box.
                Vector3 off = (turn.From(cell, 96, 0f) - before.ToCells(centre)) * before.CellSize - (cell - now.ToCells(centre)) * now.CellSize;
                worstAir = MathF.Max(worstAir, off.Length());

                // The gas at the hull keeps the direction it has on the craft.
                Vector3 wind = Direction(random), seen = new(Vector3.Dot(wind, now.AxisX), Vector3.Dot(wind, now.AxisY), Vector3.Dot(wind, now.Flow));
                Vector3 was = new(Vector3.Dot(wind, before.AxisX), Vector3.Dot(wind, before.AxisY), Vector3.Dot(wind, before.Flow));
                worstTurned = MathF.Max(worstTurned, Vector3.Distance(turn.Rotate(seen, 1f), was));

                // The box turns in the air no more than the craft turns about the airflow.
                Vector3 a = Vector3.Transform(before.AxisX, attitude), b = Vector3.Transform(now.AxisX, next);
                worstRoll = MathF.Max(worstRoll, MathF.Abs(Vector3.Distance(a, b) - 2.8f / 60f * MathF.Abs(Vector3.Dot(axis, air))));
                agree = MathF.Max(agree, Vector3.Distance(now.Flow, Vector3.Transform(air, Quaternion.Conjugate(next))));
                (before, attitude) = (now, next);
            }
        }

        checks.Check(worstHull < 2e-3f, $"gas that goes with the hull comes from the same place on the craft (worst {worstHull:E1} cells)");
        checks.Check(worstAir < 1e-3f, $"gas that stays with the airflow from the same place in the air (worst {worstAir:E1} m)");
        checks.Check(worstTurned < 1e-4f, $"and its wind is turned the same way (worst {worstTurned:E1})");
        checks.Check(worstRoll < 1e-3f, $"the box does not roll in the air by itself (worst {worstRoll:E1} rad a frame)");
        checks.Check(agree < 1e-4f, $"and stays on the airflow (worst {agree:E1})");
        checks.Check(most > 1.5f, $"at 2.8 rad/s the hull moves up to {most:F1} cells a frame, more than the 1.5 of the gas at the usual pace");

        GasPlacement still = GasPlacement.Around(centre, half, air, 96), same = GasPlacement.Around(centre, half, air, 96, in still);
        checks.Check(GasTurn.Shift(in still, in same, centre, half) < GasTurn.LeastShift * 0.01f, "a craft that holds its attitude has its gas left alone");
        GasPlacement round = GasPlacement.Around(centre, half, -air, 96, in still);
        GasTurn about = GasTurn.Between(in still, in round, centre);
        checks.Check(Finite(round.AxisX) && Finite(about.Turn) && about.Turn.Length() <= 1.001f, "turned right round in one frame it stays finite");
    }

    private static void Pace(CheckRunner checks)
    {
        checks.Check(new Haste().Pace == 1f, "the usual pace to begin with");
        (float calm, float least) = Spin(0.45f, 5f);
        checks.Check(calm == 1f && least == 1f, "and for a craft that turns slowly");
        (float slow, _) = Spin(1f, 5f);
        (float tumble, float held) = Spin(2.5f, 5f);
        (float wild, _) = Spin(9f, 5f);
        checks.Check(MathF.Abs(slow - 2f) < 0.05f && MathF.Abs(tumble - 5f) < 0.05f && MathF.Abs(wild - Haste.Most) < 0.05f,
            $"it rises with the turn, up to {Haste.Most} ({slow:F2}, {tumble:F2}, {wild:F2})");

        // At any rate up to that limit the gas crosses the box several times faster than the ends of the hull swing.
        float gas = DetailPlanner.StepsPerFrame(96) * 60f * 0.25f / 96f;
        checks.Check(gas * tumble > 4f * 2.5f / GasPlacement.WidthOverCraft, $"the gas then moves {gas * tumble * GasPlacement.WidthOverCraft / 2.5f:F1} times as fast as the ends of the hull");

        var placed = new Haste();
        for (int i = 0; i < 60; i++) placed.Observe(Vector3.UnitZ, 1.0 / 60.0);
        placed.Observe(Vector3.UnitX, 1.0 / 60.0);
        placed.Observe(Vector3.UnitX, 1.0 / 60.0);
        checks.Check(placed.Pace == 1f, "a craft put down in another attitude has not turned");
        placed.Observe(new Vector3(float.NaN), 1.0 / 60.0);
        placed.Observe(Vector3.UnitX, 0.0);
        placed.Observe(Vector3.UnitX, 1.0 / 60.0);
        checks.Check(placed.Pace == 1f, "broken values and frames without time leave it alone");

        // What the pace costs.
        bool afford = true, keeps = true;
        for (float pace = 1f; pace <= Haste.Most; pace += 0.05f)
        {
            foreach (int full in DetailPlanner.Tiers)
            {
                int cells = DetailPlanner.Hurried(full, 0, pace);
                afford &= cells == 32 || DetailPlanner.Cost(cells) * pace <= DetailPlanner.MostOver * DetailPlanner.Cost(full) + 1e-4f;
                // A pace that wobbles by a tenth finds its box once and keeps it.
                int up = DetailPlanner.Hurried(full, cells, pace * 1.1f), down = DetailPlanner.Hurried(full, up, pace);
                keeps &= down == up && DetailPlanner.Hurried(full, down, pace * 1.1f) == up;
            }
        }

        checks.Check(afford, "a faster pace has a coarser box, so that it costs about the same");
        checks.Check(DetailPlanner.Hurried(96, 96, 1f) == 96 && DetailPlanner.Hurried(96, 96, 1.45f) == 96 && DetailPlanner.Hurried(96, 96, 5f) == 64
                     && DetailPlanner.Hurried(96, 64, 1.45f) == 64 && DetailPlanner.Hurried(96, 64, 1.15f) == 96 && DetailPlanner.Hurried(32, 32, 8f) == 32,
            "an easy turn keeps the full box, a tumble has the next smaller, and it changes back later than it changed");
        checks.Check(keeps, "nothing in between switches back and forth");

        QualityProfile medium = QualityProfile.For(PlasmaQuality.Medium);
        var pieces = new DetailRequest[12];
        var order = new int[12];
        for (int i = 0; i < pieces.Length; i++) pieces[i] = new DetailRequest { Pixels = 100f + i, Pace = i == 3 ? 1f : 5f };
        DetailPlanner.Plan(pieces, order, medium, 1f);
        float cost = pieces.Sum(p => DetailPlanner.Cost(p.Cells) * p.PaceGiven);
        checks.Check(cost <= (1f + DetailPlanner.SmallestShare) * medium.Budget + 0.2f && pieces.All(p => p.PaceGiven == p.Pace),
            $"a craft broken into twelve tumbling pieces stays within the budgets ({cost:F2}; {string.Join(", ", pieces.Select(p => $"{p.Cells} at {p.PaceGiven:F1}"))})");
        int[] was = [.. pieces.Select(p => p.Cells)];
        var random = new Random(3);
        bool same = true;
        for (int round = 0; round < 200; round++)
        {
            for (int i = 0; i < pieces.Length; i++)
                (pieces[i].Current, pieces[i].Pixels, pieces[i].Pace) = (pieces[i].Cells, 100f * (1f + 0.3f * random.NextSingle()), i == 3 ? 1f : 3f + 3f * random.NextSingle());
            DetailPlanner.Plan(pieces, order, medium, 1f);
            same &= pieces.Select(p => p.Cells).SequenceEqual(was);
        }

        checks.Check(same, "and pieces that look larger and smaller and turn faster and slower by turns keep their boxes");
        var crowd = new DetailRequest[64];
        var places = new int[64];
        for (int i = 0; i < crowd.Length; i++) crowd[i] = new DetailRequest { Pixels = 100f, Pace = 8f };
        DetailPlanner.Plan(crowd, places, medium, 1f);
        cost = crowd.Sum(p => DetailPlanner.Cost(p.Cells) * p.PaceGiven);
        checks.Check(cost < (1f + DetailPlanner.SmallestShare) * medium.Budget + 64 * DetailPlanner.Cost(32) && crowd.All(p => p.PaceGiven >= 1f),
            $"64 of them too, some at the usual pace ({cost:F2})");

        static (float Pace, float Least) Spin(float rate, float seconds)
        {
            var haste = new Haste();
            float least = float.MaxValue;
            for (int i = 0; i < seconds * 60f; i++)
            {
                float angle = rate * i / 60f;
                haste.Observe(new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)), 1.0 / 60.0);
                least = MathF.Min(least, haste.Pace);
            }

            return (haste.Pace, least);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // SolveClock

    private static void Settling(CheckRunner checks)
    {
        const double frame = 1.0 / 60.0;
        foreach (int cells in DetailPlanner.Tiers)
        {
            var clock = new SolveClock();
            checks.Check(clock.Settled && clock.Take(cells, frame, 1f, false) == 0, $"{cells} cells: a clock never started sleeps");
            clock.Restart(cells);
            int total = 0, frames = 0;
            while (!clock.Settled && frames < 10000)
            {
                total += clock.Take(cells, frame, 1f, false);
                frames++;
            }

            int needed = (int)(SolveClock.SettlePerCell * cells);
            checks.Check(total >= needed && total < needed + SolveClock.MaxSteps, $"{cells} cells: new gas settles after {needed} steps ({total})");
            checks.Check(Math.Abs(frames - 256) <= 2, $"{cells} cells: in 4.3 s at 60 frames a second ({frames} frames)");
            checks.Check(clock.Take(cells, frame, 1f, false) == 0 && clock.Take(cells, 5.0, 2f, false) == 0, $"{cells} cells: then it sleeps");
        }

        checks.Check(Steps(96, 60, 1.0 / 60.0, 1f) == 360 && Math.Abs(Steps(96, 120, 1.0 / 120.0, 1f) - 360) <= 1 && Math.Abs(Steps(96, 30, 1.0 / 30.0, 1f) - 360) <= 1,
            "a second of 30, 60 or 120 frames makes the same steps");
        checks.Check(Math.Abs(Steps(32, 600, 1.0 / 240.0, 0.25f) - 75) <= 1, "parts of a step carry over to the next frame");
        checks.Check(Math.Abs(Steps(96, 60, 1.0 / 60.0, 0.5f) - 180) <= 1, "solver speed scales the steps");

        var slow = new SolveClock();
        slow.Restart(128);
        checks.Check(slow.Take(128, 3.0, 2f, false) == SolveClock.MaxSteps && slow.Take(128, frame, 1f, false) <= 9, "a frame that hung makes 16 steps at most, and none are left over");
        checks.Check(slow.Take(128, -1.0, 1f, false) == 0 && slow.Take(128, 0.0, 1f, false) == 0, "no time, no steps");

        var always = new SolveClock();
        int made = 0;
        for (int i = 0; i < 100; i++) made += always.Take(96, frame, 1f, true);
        checks.Check(made is >= 599 and <= 600 && always.Settled, "with always solve, settled gas is solved on");
        always.Take(32, 0.02, 1f, true);
        always.Take(32, frame, 1f, false);
        checks.Check(always.Take(32, 0.001, 1f, true) == 0, "asleep it forgets the step it was part way through");
    }

    private static int Steps(int cells, int frames, double seconds, float speed)
    {
        var clock = new SolveClock();
        clock.Restart(cells);
        int total = 0;
        for (int i = 0; i < frames; i++) total += clock.Take(cells, seconds, speed, false);
        return total;
    }

    private static void Stirring(CheckRunner checks)
    {
        const int cells = 64;
        const float full = SolveClock.SettlePerCell * cells;
        SolveClock clock = Settled(cells, Vector3.UnitZ, 20f);
        checks.Check(!clock.Observe(Vector3.UnitZ, 20f, cells) && !clock.Observe(Tilt(0.19f), 20.5f, cells) && clock.Settled,
            "a turn under 0.2 degrees or a Mach change under 3% is ignored");
        checks.Check(clock.Observe(Tilt(0.25f), 20f, cells) && MathF.Abs(clock.Remaining - SolveClock.LeastShare * full) < 1e-2f, "a turn just over it takes the least share of a full settling");

        clock = Settled(cells, Vector3.UnitZ, 20f);
        checks.Check(clock.Observe(Vector3.UnitZ, 21f, cells) && MathF.Abs(clock.Remaining - SolveClock.LeastShare * full) < 1e-2f, "so does a change of speed");
        clock = Settled(cells, Vector3.UnitZ, 20f);
        clock.Observe(Tilt(3f), 20f, cells);
        checks.Check(MathF.Abs(clock.Remaining / full - 0.4987f) < 2e-3f, "3 degrees take half");
        clock = Settled(cells, Vector3.UnitZ, 20f);
        clock.Observe(Tilt(90f), 20f, cells);
        checks.Check(clock.Remaining == full, "90 degrees take all, and no more");

        // Slow creep: each frame's turn is too small to see, but it is measured from the airflow last solved for.
        clock = Settled(cells, Vector3.UnitZ, 20f);
        int noticed = 0;
        for (int i = 1; i <= 100; i++) if (clock.Observe(Tilt(0.05f * i), 20f, cells)) noticed++;
        checks.Check(noticed is >= 19 and <= 25, $"a creep of 0.05 degrees a frame is followed every 0.2 degrees or so ({noticed} times in 5)");
        clock = Settled(cells, Vector3.UnitZ, 20f);
        noticed = 0;
        for (int i = 1; i <= 100; i++) if (clock.Observe(Vector3.UnitZ, 20f * MathF.Pow(1.002f, i), cells)) noticed++;
        checks.Check(noticed is >= 5 and <= 7, $"and a slow change of speed every 3% ({noticed} times in 22%)");

        // A large turn arrives over several frames while the gas is being solved.
        bool adds = true;
        foreach (int frames in new[] { 1, 5, 10, 30 })
        {
            clock = Settled(cells, Vector3.UnitZ, 20f);
            int taken = 0;
            for (int i = 1; i <= frames; i++)
            {
                clock.Observe(Tilt(30f * i / frames), 20f, cells);
                taken += clock.Take(cells, 1.0 / 60.0, 1f, false);
            }

            adds &= clock.Remaining + taken >= full && clock.Remaining <= full && clock.Remaining > 0.85f * full;
        }

        checks.Check(adds, "30 degrees settle the gas anew, in one frame or spread over 30");

        clock = Settled(cells, Vector3.UnitZ, 20f);
        clock.Observe(Tilt(40f), 20f, cells);
        int after = 0;
        for (int i = 0; i < 400; i++)
        {
            clock.Observe(Tilt(40f), 20f, cells);
            after += clock.Take(cells, 1.0 / 60.0, 1f, false);
        }

        checks.Check(clock.Settled && after >= full && after < full + SolveClock.MaxSteps, "once the airflow holds still the gas settles and sleeps again");
    }

    /// <summary>A clock whose gas has settled in this airflow.</summary>
    private static SolveClock Settled(int cells, Vector3 flow, float mach)
    {
        var clock = new SolveClock();
        clock.Observe(flow, mach, cells);
        while (!clock.Settled) clock.Take(cells, 1.0 / 60.0, 1f, false);
        return clock;
    }

    private static Vector3 Tilt(float degrees) => new(MathF.Sin(degrees * MathF.PI / 180f), 0f, MathF.Cos(degrees * MathF.PI / 180f));

    // ---------------------------------------------------------------------------------------------------------
    // CraftShape

    private static void Shape(CheckRunner checks)
    {
        CraftShape end = CraftShape.FromBox(new Vector3(2f, 1f, 5f), Vector3.UnitZ);
        checks.Check(MathF.Abs(end.FrontExtent - 5f) < 1e-5f && MathF.Abs(end.MajorRadius - 2f) < 1e-5f && MathF.Abs(end.MinorRadius - 1f) < 1e-5f,
            "end-on, a box gives back its half-extents");
        checks.Near(end.BodyRadius, Math.Sqrt(2 * 1 * CraftShape.Fill), 1e-5, "the body's disc has 0.8 of the box's ellipse");
        CraftShape side = CraftShape.FromBox(new Vector3(2f, 1f, 5f), Vector3.UnitX);
        checks.Check(MathF.Abs(side.FrontExtent - 2f) < 1e-5f && MathF.Abs(side.MajorRadius - 5f) < 1e-5f && MathF.Abs(side.MinorRadius - 1f) < 1e-5f, "side-on it is long across the flow");

        CraftShape capsule = CraftShape.FromBox(new Vector3(2f, 2f, 1.2f), Vector3.UnitZ), rocket = CraftShape.FromBox(new Vector3(2f, 2f, 40f), Vector3.UnitZ);
        checks.Check(capsule.Bluntness == CraftShape.MostBluntness && rocket.Bluntness == CraftShape.LeastBluntness
                     && CraftShape.FromBox(new Vector3(2f, 2f, 4f), Vector3.UnitZ).Bluntness is > CraftShape.LeastBluntness and < CraftShape.MostBluntness,
            "a capsule is blunt, a rocket nose first is sharp, others in between");

        var random = new Random(11);
        bool sane = true, symmetric = true, scales = true, smooth = true;
        for (int i = 0; i < 2000; i++)
        {
            var half = new Vector3(Size(random), Size(random), Size(random));
            Vector3 flow = Direction(random);
            CraftShape s = CraftShape.FromBox(half, flow);
            float longest = half.Length();
            sane &= s.MajorRadius >= s.MinorRadius && s.MinorRadius >= 0f && s.MajorRadius <= longest * 1.0001f && s.FrontExtent <= longest * 1.0001f
                    && s.BodyRadius <= s.MajorRadius && s.BodyRadius > 0f && s.Bluntness is >= CraftShape.LeastBluntness and <= CraftShape.MostBluntness;
            symmetric &= Close(s, CraftShape.FromBox(half, -flow)) && Close(s, CraftShape.FromBox(-half, flow));
            CraftShape twice = CraftShape.FromBox(2f * half, flow);
            scales &= MathF.Abs(twice.BodyRadius / s.BodyRadius - 2f) < 2e-2f && MathF.Abs(twice.Bluntness - s.Bluntness) < 2e-3f;
            CraftShape near = CraftShape.FromBox(half, Vector3.Normalize(flow + 1e-3f * Direction(random)));
            smooth &= MathF.Abs(near.MajorRadius - s.MajorRadius) < 1e-2f * longest && MathF.Abs(near.FrontExtent - s.FrontExtent) < 1e-2f * longest;
        }

        checks.Check(sane, "2000 boxes: major at least minor, none wider than the box, bluntness 0.45..0.9");
        checks.Check(symmetric, "the same from behind");
        checks.Check(scales, "twice the box is twice the shape, as blunt");
        checks.Check(smooth, "a small turn changes it little");
        checks.Check(CraftShape.FromBox(new Vector3(float.NaN, 1f, 1f), Vector3.UnitZ) == default && CraftShape.FromBox(new Vector3(1f, float.PositiveInfinity, 1f), Vector3.UnitZ) == default,
            "a box that is not finite gives no shape");
        CraftShape none = CraftShape.FromBox(Vector3.Zero, Vector3.Zero);
        checks.Check(none.BodyRadius == 0f && float.IsFinite(none.Bluntness), "an empty box gives an empty shape");
    }

    private static bool Close(in CraftShape a, in CraftShape b)
    {
        float e = 2e-3f * (a.MajorRadius + a.FrontExtent);
        return MathF.Abs(a.FrontExtent - b.FrontExtent) < e && MathF.Abs(a.MajorRadius - b.MajorRadius) < e && MathF.Abs(a.MinorRadius - b.MinorRadius) < e;
    }

    // ---------------------------------------------------------------------------------------------------------
    // PlasmaFrame

    private static void Frame(CheckRunner checks)
    {
        var fresh = new PlasmaFrame();
        checks.Check(fresh.ShockBrightness == 1f && fresh.TrailBrightness == 1f && fresh.StreamerBrightness == 1f
                     && fresh.SparkBrightness == 1f && fresh.SparkLength == 1f && fresh.SparkSize == 1f
                     && fresh.FrontOpacity == 1f && fresh.TrailOpacity == 1f, "a new frame's multipliers are 1");
        checks.Check(fresh.ShockRadiance == Vector3.Zero && fresh.WakeRadiance == Vector3.Zero && fresh.HullRadiance == Vector3.Zero
                     && fresh.TrailLength == 0f && fresh.StreamerLength == 0f && fresh.SparkRate == 0f, "and it shows nothing");
    }

    // ---------------------------------------------------------------------------------------------------------

    private static Vector3 ToCells(in GasPlacement box, Vector3 p)
    {
        var point = new Vector4(p, 1f);
        return new Vector3(Vector4.Dot(box.CellRow(box.AxisX), point), Vector4.Dot(box.CellRow(box.AxisY), point), Vector4.Dot(box.CellRow(box.Flow), point));
    }

    private static Vector3 Direction(Random random)
    {
        while (true)
        {
            Vector3 v = new(random.NextSingle() * 2f - 1f, random.NextSingle() * 2f - 1f, random.NextSingle() * 2f - 1f);
            if (v.LengthSquared() is > 0.01f and < 1f) return Vector3.Normalize(v);
        }
    }

    /// <summary>Half-extents from a strut to a large station.</summary>
    private static float Size(Random random) => 0.3f * MathF.Pow(100f, random.NextSingle());

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
