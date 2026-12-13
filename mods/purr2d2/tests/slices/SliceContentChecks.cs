using System.Diagnostics;
using Purr2D2.Cutting;
using Purr2D2.Rendering;
using Purr2D2.Slicing;
using static SliceCutOracle;

/// <summary>Cuts every part, tree and rock of a mod or of the game, and then the fragments.</summary>
internal static class SliceContentChecks
{
    internal static void Run(string root, bool time)
    {
        var models = SliceContent.Load(root).ToArray(); Require(models.Length > 0, $"{root} has no parts");
        var failures = new List<string>(); int cuts = 0; var gate = new object(); string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        Parallel.ForEach(models, model =>
        {
            int k = 0;
            foreach (var plane in Planes(model))
            {
                k++;
                for (int depth = 0, side = k % 2; depth < (k <= 4 ? 3 : 1); depth++)
                    try
                    {
                        // A fragment, then a fragment of a fragment.
                        var input = depth == 0 ? model.Input(plane) : Restore(_last!, new(new CutPoint(k - 2.5, 1.3 - depth, .7), 0));
                        _last = Cut(input, recut: depth > 0, solid: depth == 0).Slice.Fragments[side]; Interlocked.Increment(ref cuts);
                    }
                    catch (Exception error) { lock (gate) failures.Add($"{model.Name}, plane {k}, cut {depth + 1}: {error.GetType().Name} {error.Message}" + (error.GetType() == typeof(Exception) ? "" : "\n" + error.StackTrace)); break; }
            }
        });
        foreach (string failure in failures.Order().Take(25)) Console.WriteLine("FAIL: " + failure);
        Require(failures.Count == 0, $"{failures.Count} cuts of {name} failed");
        Console.WriteLine($"PASS: {cuts:N0} cuts of {models.Length:N0} models from {name}");
        if (time) Time(models.Where(m => !m.Name.Contains("SubPart", StringComparison.OrdinalIgnoreCase)).ToArray());
    }

    [ThreadStatic] private static CpuFragmentAsset? _last;

    private static IEnumerable<SlicePlane> Planes(SliceModel model)
    {
        // Through random points of the surface: mostly the middle of things, sometimes right along an edge of the part.
        var meshes = model.Groups.Select(g => g.Load()).Where(m => m.Corners.Length > 0).ToArray(); var random = new Random(model.Faces);
        for (int k = 0; k < 8; k++)
        {
            var mesh = meshes[random.Next(meshes.Length)]; var at = mesh.Positions[mesh.Corners[random.Next(mesh.Corners.Length)]];
            var normal = k < 3 ? new CutPoint(k == 0 ? 1 : 0, k == 1 ? 1 : 0, k == 2 ? 1 : 0) : new CutPoint(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5);
            yield return new(normal, CutPoint.Dot(normal, at));
        }
    }

    private static void Time(SliceModel[] models)
    {
        for (int i = 0; i < 40; i++) foreach (var plane in Planes(models[0])) SliceGeometryWork.Calculate(models[0].Input(plane), default, _ => { });
        Thread.Sleep(500); // The runtime replaces the first, slow version of the code in the background.
        var rows = models.Select(model => (model, Ms: Planes(model).Average(plane => Enumerable.Range(0, 5).Min(_ =>
        {
            long start = Stopwatch.GetTimestamp(); SliceGeometryWork.Calculate(model.Input(plane), default, _ => { }); return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        })))).OrderByDescending(r => r.Ms).ToArray();
        Console.WriteLine($"Whole calculation of a cut: median {rows[rows.Length / 2].Ms:F1} ms");
        foreach (var (model, ms) in rows.Take(12)) Console.WriteLine($"  {ms,6:F1} ms  {model.Faces,7:N0} triangles  {model.Name}");
    }
}
