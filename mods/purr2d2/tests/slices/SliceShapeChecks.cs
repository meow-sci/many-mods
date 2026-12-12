using System.Text;
using System.Xml.Linq;
using Brutal.Numerics;
using Purr2D2.Cutting;
using Purr2D2.Rendering;
using Purr2D2.Slicing;
using static SliceCutOracle;

/// <summary>Cuts whose result can be calculated by hand.</summary>
internal static class SliceShapeChecks
{
    internal static void Run()
    {
        Halves(); Rings(); PlaneOnGeometry(); Misses(); Attributes(); Detail(); Scales(); Groups();
        Console.WriteLine("PASS: exact volumes, cut faces, masses, inertia and textures of simple shapes");
    }

    private static void Halves()
    {
        var (slice, pieces) = Cut(Input(SliceShape.Cube(), new(0, 1, 0), .3));
        Near(pieces[0].Volume, .7, "upper volume"); Near(pieces[1].Volume, .3, "lower volume"); Near(slice.Fragments[1].MassKg, 30, "lower mass", 1e-4);
        foreach (var piece in pieces) Near(piece.CapArea, 1, "cut face");
        Require(slice.MovedMetres == 0, "a plane through the middle does not move");
        var inertia = slice.Fragments[0].Frame.PrincipalSpecificInertia; // A 1 × 0.7 × 1 block.
        Near(inertia.X, (1 + .49) / 12, "smallest moment"); Near(inertia.Z, 2 / 12d, "largest moment");
        var centre = slice.Fragments[0].Frame.Centroid; Near(centre.X, .5, "centre"); Near(centre.Y, .65, "centre"); Near(centre.Z, .5, "centre");

        // Through the centre at any angle: equal halves, and the cut faces match the plane exactly.
        var random = new Random(7);
        for (int i = 0; i < 40; i++)
        {
            var normal = new CutPoint(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5);
            (_, pieces) = Cut(Input(SliceShape.Cube(), normal, CutPoint.Dot(normal, new(.5, .5, .5)))); // Not a unit normal: the plane is the same.
            Near(pieces[0].Volume, .5, "half"); Near(pieces[1].Volume, .5, "half"); Near(pieces[0].CapArea, pieces[1].CapArea, "both cut faces");
        }
    }

    private static void Rings()
    {
        const int sides = 48; double polygon = sides * Math.Sin(2 * Math.PI / sides) / 2, ring = polygon * (1 - .64);
        foreach (var piece in Cut(Input(SliceShape.Tube(.8f, 1, 2, sides), new(0, 1, 0), .9)).Pieces) Near(piece.CapArea, ring, "the cut of a pipe is a ring");
        // Lengthwise: two separate strips.
        foreach (var piece in Cut(Input(SliceShape.Tube(.8f, 1, 2, sides), new(0, 0, 1), 0)).Pieces) Near(piece.CapArea, .8, "a pipe cut along its axis leaves two strips", 1e-5);
        // A cavity is a second surface inside the first, and a solid core a third.
        var nested = SliceShape.Box(new(-1, -1, -1), new(1, 1, 1)).Add(SliceShape.Box(new(-.5f, -.5f, -.5f), new(.5f, .5f, .5f)), reversed: true).Add(SliceShape.Box(new(-.25f, -.25f, -.25f), new(.25f, .25f, .25f)));
        foreach (var piece in Cut(Input(nested, new(1, 0, 0), .1)).Pieces) Near(piece.CapArea, 4 - 1 + .25, "cavities stay open and cores stay solid");
        var apart = SliceShape.Cube().Add(SliceShape.Cube(), offset: new(3, 0, 0));
        foreach (var piece in Cut(Input(apart, new(0, 1, 0), .5)).Pieces) Near(piece.CapArea, 2, "separate solids are capped separately");
    }

    private static void PlaneOnGeometry()
    {
        // Exactly along a row of vertices and edges, and through corners: the plane is kept, nothing is nudged.
        var grid = SliceShape.Box(new(0, 0, 0), new(1, 1, 1), 4);
        foreach (double offset in new[] { .25, .5, .75 })
        {
            var (slice, pieces) = Cut(Input(grid, new(0, 1, 0), offset));
            Near(pieces[1].Volume, offset, "volume below a plane along edges"); Near(pieces[0].CapArea, 1, "cut face along edges"); Require(slice.MovedMetres == 0, "a plane along edges does not move");
        }
        Near(Cut(Input(grid, new(1, 1, 0), 1)).Pieces[0].CapArea, Math.Sqrt(2), "cut face through opposite edges");
        Near(Cut(Input(SliceShape.Sphere(1, 24), new(0, 1, 0), 0)).Pieces[0].CapArea, 24 * Math.Sin(2 * Math.PI / 48), "cut face along the equator", 1e-5);
    }

    private static void Misses()
    {
        // A grazing or missing plane keeps its direction and takes off a thin slice.
        foreach (double offset in new[] { 0, 1, 1 + 1e-9, -5, 40 })
        {
            var (slice, pieces) = Cut(Input(SliceShape.Cube(), new(0, 1, 0), offset));
            Near(Math.Min(pieces[0].Volume, pieces[1].Volume), SliceGeometryWork.MinimumSlice, "smallest slice"); Require(slice.MovedMetres > 0, "a moved plane is reported");
        }
    }

    private static void Attributes()
    {
        var random = new Random(3);
        for (int i = 0; i < 12; i++)
        {
            var normal = new CutPoint(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5);
            var (slice, _) = Cut(Input(SliceShape.Box(new(0, 0, 0), new(1, 1, 1), 3), normal, CutPoint.Dot(normal, new(.4, .5, .6))));
            foreach (var asset in slice.Fragments)
                foreach (var upload in asset.Uploads)
                {
                    if (upload.Name.EndsWith("_cap", StringComparison.Ordinal)) continue;
                    var (positions, normals, uvs, _) = Decode(upload);
                    for (int k = 0; k < positions.Length; k++)
                    {
                        var p = Source(asset, positions[k]) + asset.Frame.Centroid; var n = Source(asset, normals[k]);
                        Near(uvs[k].X, p.X * .25 + p.Z * .5, "texture along the cut", 2e-6); Near(uvs[k].Y, p.Y * .5 - p.Z * .125, "texture along the cut", 2e-6);
                        Near(Math.Max(Math.Abs(n.X), Math.Max(Math.Abs(n.Y), Math.Abs(n.Z))), 1, "normals of the uncut sides", 1e-6);
                    }
                }
        }
        static CutPoint Source(CpuFragmentAsset asset, float3 p) { var q = double3.Transform(new double3(p.X, p.Y, p.Z), asset.Frame.FragmentToSource); return new(q.X, q.Y, q.Z); }
    }

    private static void Detail()
    {
        var sphere = SliceShape.Sphere(1, 160); double whole = 4 * Math.PI / 3;
        foreach (int limit in new[] { 30_000, 8_000, 1_000 })
        {
            var (slice, pieces) = Cut(Input(sphere, new(.3, 1, .2), .1) with { TriangleLimit = limit });
            int triangles = slice.Fragments.Sum(f => f.Uploads.Sum(u => u.IndexBytes / 12));
            Require(triangles < limit * 1.5, $"{triangles} triangles for a detail of {limit}"); Near(pieces.Sum(p => p.Volume), whole, "merging detail keeps the shape", limit < 5000 ? .12 : .03);
        }
    }

    private static void Scales()
    {
        foreach (float size in new[] { .004f, .1f, 30, 2000 })
            foreach (float away in new[] { 0f, 40f })
            {
                // Positions are stored as floats: next to the origin, or a vessel's length away from it.
                var shape = SliceShape.Box(new(0, 0, 0), new(1, 1, 1), 2).Map(p => p * size); var transform = double4x4.CreateTranslation(new double3(away, -away, away / 2));
                var input = new SliceInput([new([shape.Primitive()], transform)], new(new(0, 1, 0), -away + size * .25), Materials(1), 5);
                var (_, pieces) = Cut(input); Near(pieces[1].Volume / Math.Pow(size, 3), .25, $"{size} m cube, {away} m away", 1e-4);
            }
        var mirrored = new SliceInput([new([SliceShape.Cube().Primitive()], double4x4.CreateScale(-1, 2, 1))], new(new(0, 1, 0), 1), Materials(1), 5);
        Near(Cut(mirrored).Pieces.Sum(p => p.Volume), 2, "a mirrored part still faces outwards");
    }

    private static void Groups()
    {
        SliceSource[] groups = [SliceShape.Cube().Source(0), SliceShape.Box(new(0, 1, 0), new(1, 2, 1)).Source(1), SliceShape.Box(new(0, 5, 0), new(1, 6, 1)).Source(2)];
        var (slice, pieces) = Cut(new(groups, new(new(0, 1, 0), 1.5), Materials(3), 30));
        Near(pieces[0].Volume, 1.5, "subparts above, at or below the plane"); Near(pieces[0].CapArea, 1, "only the subpart that is cut gets a cut face");
        Require(slice.Fragments[0].Uploads.Length == 3 && slice.Fragments[1].Uploads.Length == 3, "every material keeps its own surface");
    }

    internal static Dictionary<int, SliceMaterialData> Materials(int count) => Enumerable.Range(0, count).ToDictionary(i => i, i => new SliceMaterialData("Material" + i, i % 4 == 3));
    internal static SliceInput Input(SliceShape shape, CutPoint normal, double offset) => new([shape.Source()], new(normal, offset), Materials(1), 100);
    private static void Near(double value, double expected, string what, double tolerance = 1e-6) =>
        Require(Math.Abs(value - expected) <= tolerance * Math.Max(1, Math.Abs(expected)), $"{what}: {value} instead of {expected}");
}
