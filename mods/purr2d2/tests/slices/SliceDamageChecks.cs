using Brutal.Numerics;
using Purr2D2.Cutting;
using Purr2D2.Slicing;
using static SliceCutOracle;

/// <summary>Meshes that no modelling tool should export. Each of them still has to come apart into two closed fragments.</summary>
internal static class SliceDamageChecks
{
    internal static void Run(int rounds)
    {
        var failures = new List<string>(); int cuts = 0; var gate = new object();
        var cases = Enumerable.Range(0, rounds).SelectMany(seed => Shapes(seed).SelectMany(shape => Damage(shape.Name, shape.Shape, seed))).ToArray();
        var running = new System.Collections.Concurrent.ConcurrentDictionary<string, long>();
        using var watchdog = new Timer(_ =>
        {
            foreach (var (name, started) in running)
                if (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds > 20) { Console.WriteLine($"FAIL: {name} never finishes"); Environment.Exit(1); }
        }, null, 5000, 5000);
        Parallel.ForEach(cases, item =>
        {
            var random = new Random(item.Seed * 7919 + item.Name.Length);
            for (int k = 0; k < 4; k++)
            {
                var normal = k == 0 ? new CutPoint(0, 1, 0) : new CutPoint(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5);
                var finite = item.Primitive.Positions.Where(p => float.IsFinite(p.X + p.Y + p.Z)).ToArray(); var at = finite[random.Next(finite.Length)];
                string name = $"{item.Name} (round {item.Seed}, plane {k})"; running[name] = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    var input = new SliceInput([new([item.Primitive], double4x4.Identity)], new(normal, CutPoint.Dot(normal, new(at.X, at.Y, at.Z)) + (k == 3 ? .01 : 0)), SliceShapeChecks.Materials(1), 10);
                    var (slice, _) = Cut(input, solid: false); Interlocked.Increment(ref cuts);
                    Cut(Restore(slice.Fragments[k % 2], new(new(normal.Z + .1, normal.X, -normal.Y), 0)), recut: true, solid: false); Interlocked.Increment(ref cuts);
                }
                catch (Exception error) { lock (gate) failures.Add($"{name}: {error.GetType().Name} {error.Message}" + (error.GetType() == typeof(Exception) ? "" : "\n" + error.StackTrace)); }
                running.TryRemove(name, out long _);
            }
        });
        foreach (string failure in failures.Order().Take(25)) Console.WriteLine("FAIL: " + failure);
        Require(failures.Count == 0, $"{failures.Count} cuts of damaged meshes failed");
        Console.WriteLine($"PASS: {cuts:N0} cuts of {cases.Length:N0} damaged meshes");
    }

    private static IEnumerable<(string Name, SliceShape Shape)> Shapes(int seed)
    {
        var random = new Random(seed);
        yield return ("cube", SliceShape.Cube()); yield return ("grid", SliceShape.Box(new(0, 0, 0), new(1, 1, 1), 5)); yield return ("sphere", SliceShape.Sphere(1, 10));
        yield return ("pipe", SliceShape.Tube(.9f, 1, 2, 20)); yield return ("foil", SliceShape.Box(new(0, 0, 0), new(1, 1, 1e-5f), 3)); yield return ("needle", SliceShape.Box(new(0, 0, 0), new(1e-4f, 2, 1e-4f), 2));
        yield return ("sheet", new SliceShape().Triangle(new(0, 0, 0), new(1, 0, 0), new(1, 1, .1f)).Triangle(new(0, 0, 0), new(1, 1, .1f), new(0, 1, 0)));
        yield return ("flat", SliceShape.Box(new(0, 0, 0), new(1, 1, 1), 3).Map(p => new(p.X, p.Y, 0))); yield return ("triangle", new SliceShape().Triangle(new(0, 0, 0), new(1, 0, 0), new(.2f, 1, .3f)));
        yield return ("soup", SliceShape.Soup(60, random));
        var crossing = new SliceShape();
        for (int i = 0; i < 6; i++)
        {
            var a = new float3(random.NextSingle(), random.NextSingle(), random.NextSingle()); crossing.Add(SliceShape.Box(a, a + new float3(.8f, .6f, .7f), 2));
        }
        yield return ("crossing", crossing);
        // Three plates on one shared edge, as in the cars' bodywork.
        yield return ("fins", new SliceShape().Triangle(new(0, 0, 0), new(0, 1, 0), new(1, .5f, 0)).Triangle(new(0, 0, 0), new(0, 1, 0), new(-.5f, .5f, .8f)).Triangle(new(0, 0, 0), new(0, 1, 0), new(-.5f, .5f, -.8f)));
    }

    private static IEnumerable<(string Name, SlicePrimitive Primitive, int Seed)> Damage(string name, SliceShape shape, int seed)
    {
        Random Dice(int salt) => new(seed * 31 + salt);
        yield return Case("as it is", shape.Primitive());
        yield return Case("faces missing", Faces(shape, Dice(1), (_, r) => r.NextDouble() > .2 ? 1 : 0));
        yield return Case("faces reversed", Faces(shape, Dice(2), (_, r) => r.NextDouble() > .3 ? 1 : -1));
        yield return Case("inside out", Faces(shape, Dice(3), (_, _) => -1));
        yield return Case("faces doubled", Faces(shape, Dice(4), (_, r) => r.Next(1, 4)));
        foreach (float distance in new[] { 1e-7f, 1e-5f, 1e-3f, .05f })
        {
            var random = Dice(5); yield return Case($"corners apart by {distance}", shape.Copy().Map(p => p + new float3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f) * distance).Primitive());
        }
        var primitive = shape.Primitive();
        yield return Case("no normals", primitive with { Normals = [] }); yield return Case("no texture", primitive with { Uvs = [] });
        yield return Case("broken normals", primitive with { Normals = primitive.Normals.Select((n, i) => (i % 4) switch { 0 => new float3(float.NaN, 0, 0), 1 => default, 2 => n * 1e-18f, _ => n * 1e5f }).ToArray() });
        yield return Case("broken texture", primitive with { Uvs = primitive.Uvs.Select((u, i) => i % 3 == 0 ? new float2(float.PositiveInfinity, float.NaN) : u * 1e6f).ToArray() });
        if (shape.Faces > 8)
        {
            yield return Case("broken corners", primitive with { Positions = primitive.Positions.Select((p, i) => i % 11 == 5 ? new float3(float.NaN, p.Y, float.NegativeInfinity) : p).ToArray() });
            yield return Case("broken indices", primitive with { Indices = primitive.Indices.Select((p, i) => i % 17 == 5 ? -1 : i % 19 == 7 ? int.MaxValue : p).ToArray() });
            var random = Dice(6); yield return Case("slivers", primitive with { Indices = primitive.Indices.Select((p, i) => random.Next(9) == 0 ? primitive.Indices[i / 3 * 3] : p).ToArray() });
            var shuffled = Dice(7); yield return Case("corners swapped", primitive with { Indices = primitive.Indices.Select(p => shuffled.Next(12) == 0 ? shuffled.Next(primitive.Positions.Length) : p).ToArray() });
        }
        (string, SlicePrimitive, int) Case(string damage, SlicePrimitive p) => ($"{name}, {damage}", p, seed);
    }

    /// <param name="copies">How often a face appears; negative when it is turned around.</param>
    private static SlicePrimitive Faces(SliceShape shape, Random random, Func<int, Random, int> copies)
    {
        var source = shape.Primitive(); var indices = new List<int>();
        for (int f = 0; f < shape.Faces; f++)
        {
            int count = copies(f, random);
            for (int i = 0; i < Math.Abs(count); i++)
            { indices.Add(source.Indices[f * 3]); indices.Add(source.Indices[f * 3 + (count < 0 ? 2 : 1)]); indices.Add(source.Indices[f * 3 + (count < 0 ? 1 : 2)]); }
        }
        return source with { Indices = indices.Count > 0 ? indices.ToArray() : source.Indices };
    }
}
