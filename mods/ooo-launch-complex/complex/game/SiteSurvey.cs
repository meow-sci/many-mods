using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// Measures the ground for the launch complex (docs/complex/integration.md "Where it stands"): heights, slope, the sea,
/// the biome and the stock pads around a place, or the best places in an area. A candidate is a pad position; the
/// ground that must be flat is the disc of <c>radius</c> around the layout's <c>flatten.centre</c> from it. Main
/// thread, a tool for choosing the site: it samples the game's accurate terrain and allocates freely.
/// </summary>
internal static class SiteSurvey
{
    /// <summary>The rule of the integration page.</summary>
    public const double FlatRange = 2, SeaClearance = 3, PadDistance = 3000;
    public const string Grass = "Grass";

    /// <summary>One place in full: the disc's statistics, the decal's, the sea, biomes and stock pads.</summary>
    public static JsonObject Place(Celestial earth, SiteLayout layout, double latitude, double longitude, double radius, double step, double seaSearch)
    {
        var clock = Stopwatch.StartNew();
        var pad = SiteFrame.At(earth, latitude, longitude, 0);
        double cx = layout.Flatten.Centre.X, cy = layout.Flatten.Centre.Y;
        pad.ToLatLon(new double3(cx, cy, 0), out double centreLat, out double centreLon, out _);

        var disc = Disc(pad, cx, cy, radius, step, earth, out var biomes);
        var decal = Disc(pad, cx, cy, layout.Flatten.Radius, step * 2, earth, out _);
        double padHeight = pad.TerrainHeight(0, 0);

        // The sea: rings outward from the disc's centre, every ~50 m along each ring.
        double? sea = null;
        double seaBearing = double.NaN;
        double ringStep = Math.Max(step, 50);
        for (double r = ringStep; r <= seaSearch && sea == null; r += ringStep)
        {
            int count = Math.Max(16, (int)(2 * Math.PI * r / ringStep));
            for (int i = 0; i < count; i++)
            {
                double a = 2 * Math.PI * i / count;
                if (pad.TerrainHeight(cx + r * Math.Cos(a), cy + r * Math.Sin(a)) < 0)
                {
                    sea = r;
                    seaBearing = (90 - a * 180 / Math.PI + 360) % 360;
                    break;
                }
            }
        }

        var result = new JsonObject
        {
            ["pad"] = new JsonObject { ["latitude"] = Math.Round(latitude, 6), ["longitude"] = Math.Round(longitude, 6), ["terrainHeight"] = Math.Round(padHeight, 2) },
            ["flatCentre"] = new JsonObject { ["latitude"] = Math.Round(centreLat, 6), ["longitude"] = Math.Round(centreLon, 6), ["offset"] = new JsonArray(cx, cy) },
            ["disc"] = disc.ToJson(radius, step),
            ["decal"] = decal.ToJson(layout.Flatten.Radius, step * 2),
            ["biomes"] = Counts(biomes),
            ["seaDistance"] = sea,
            ["seaBearing"] = sea == null ? null : Math.Round(seaBearing),
            ["seaSearched"] = seaSearch,
            ["stockPads"] = StockPads(earth, pad),
        };
        result["passes"] = Rule(disc.Range, disc.Min, Majority(biomes), NearestPad(earth, pad), out string? why);
        result["why"] = why;
        result["milliseconds"] = clock.ElapsedMilliseconds;
        return result;
    }

    /// <summary>
    /// Every candidate pad in an area, <paramref name="spacing"/> metres apart, ranked by the rule: first those that pass,
    /// flattest first, then the nearest misses. Heights come from one grid of <paramref name="step"/> metres.
    /// </summary>
    public static JsonObject Search(Celestial earth, SiteLayout layout, double south, double north, double west, double east,
        double spacing, double step, double radius, int top)
    {
        if (!(north > south) || !(east > west)) throw new ArgumentException("north must be above south and east above west");
        var clock = Stopwatch.StartNew();
        double metresPerDegree = earth.MeanRadius * Math.PI / 180;
        double midLat = (south + north) / 2;
        double cosLat = Math.Cos(midLat * Math.PI / 180);
        double cx = layout.Flatten.Centre.X, cy = layout.Flatten.Centre.Y;
        // The grid covers every candidate's disc.
        double margin = Math.Sqrt(cx * cx + cy * cy) + radius + step;
        double gridSouth = south - margin / metresPerDegree, gridWest = west - margin / (metresPerDegree * cosLat);
        double dLat = step / metresPerDegree, dLon = step / (metresPerDegree * cosLat);
        int rows = (int)Math.Ceiling((north - south + 2 * margin / metresPerDegree) / dLat) + 1;
        int cols = (int)Math.Ceiling((east - west + 2 * margin / (metresPerDegree * cosLat)) / dLon) + 1;
        if ((long)rows * cols > 4_000_000) throw new ArgumentException($"{rows} x {cols} samples is too many: take a larger step or a smaller area");
        var height = new double[rows, cols];
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
            height[r, c] = earth.GetTerrainHeightFromDirCcf(earth.GetDirCcfFromLatLon(gridSouth + r * dLat, gridWest + c * dLon), true);
        long sampled = clock.ElapsedMilliseconds;
        var sea = SeaDistance(height, rows, cols, step);

        var pads = StockPadDirections(earth);
        var candidates = new List<Candidate>();
        double cLat = spacing / metresPerDegree, cLon = spacing / (metresPerDegree * cosLat);
        int reach = (int)Math.Ceiling(radius / step);
        for (double lat = south; lat <= north + 1e-9; lat += cLat)
        for (double lon = west; lon <= east + 1e-9; lon += cLon)
        {
            // The disc's centre on the grid: the flatten offset east and north of the pad.
            double centreLat = lat + cy / metresPerDegree, centreLon = lon + cx / (metresPerDegree * cosLat);
            int row = (int)Math.Round((centreLat - gridSouth) / dLat), col = (int)Math.Round((centreLon - gridWest) / dLon);
            var stats = new Stats();
            for (int dr = -reach; dr <= reach; dr++)
            for (int dc = -reach; dc <= reach; dc++)
            {
                if (dr * dr + dc * dc > reach * reach) continue;
                int rr = row + dr, cc = col + dc;
                if (rr < 0 || cc < 0 || rr >= rows || cc >= cols) continue;
                stats.Add(dc * step, dr * step, height[rr, cc]);
            }
            double padDistance = NearestPad(pads, earth.GetDirCcfFromLatLon(lat, lon), earth.MeanRadius, out string? padName);
            candidates.Add(new Candidate(lat, lon, stats, sea[row, col], padDistance, padName));
        }

        // Biomes only where it could matter: the flat and dry ones.
        foreach (var candidate in candidates.Where(c => c.Stats.Range <= FlatRange * 2 && c.Stats.Min >= 0))
        {
            var frame = SiteFrame.At(earth, candidate.Latitude, candidate.Longitude, 0);
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < 9; i++)
            {
                double a = i * Math.PI / 4, r = i == 8 ? 0 : radius * 0.7;
                string biome = Biome(earth, frame.ToCcf(new double3(cx + r * Math.Cos(a), cy + r * Math.Sin(a), 0)).Normalized());
                counts[biome] = counts.GetValueOrDefault(biome) + 1;
            }
            candidate.Biome = Majority(counts);
        }

        foreach (var candidate in candidates)
            candidate.Passes = Rule(candidate.Stats.Range, candidate.Stats.Min, candidate.Biome, candidate.PadDistance, out candidate.Why);
        var ranked = candidates.OrderByDescending(c => c.Passes)
            .ThenBy(c => c.Passes ? c.Stats.Range : Penalty(c))
            .ThenBy(c => c.Stats.SlopeDegrees)
            .Take(top).ToList();
        return new JsonObject
        {
            ["area"] = new JsonObject { ["south"] = south, ["north"] = north, ["west"] = west, ["east"] = east },
            ["grid"] = new JsonObject { ["rows"] = rows, ["cols"] = cols, ["step"] = step, ["samplingMs"] = sampled },
            ["candidates"] = candidates.Count,
            ["passing"] = candidates.Count(c => c.Passes),
            ["rule"] = $"range <= {FlatRange} m over {radius} m, lowest ground >= {SeaClearance} m, biome {Grass}, >= {PadDistance} m from a stock pad",
            ["best"] = new JsonArray(ranked.Select(c => (JsonNode)c.ToJson(radius, step)).ToArray()),
            ["milliseconds"] = clock.ElapsedMilliseconds,
        };
    }

    private static double Penalty(Candidate c) =>
        Math.Max(0, c.Stats.Range - FlatRange) + Math.Max(0, SeaClearance - c.Stats.Min) * 2
        + (c.Biome == Grass ? 0 : c.Biome == null ? 4 : 2) + Math.Max(0, PadDistance - c.PadDistance) / 500;

    private static bool Rule(double range, double lowest, string? biome, double padDistance, out string? why)
    {
        var reasons = new List<string>();
        if (range > FlatRange) reasons.Add($"not flat: {range:F1} m from lowest to highest");
        if (lowest < SeaClearance) reasons.Add($"low: {lowest:F1} m over the sea");
        if (biome != Grass) reasons.Add($"biome {biome ?? "unknown"}");
        if (padDistance < PadDistance) reasons.Add($"{padDistance:F0} m from a stock pad");
        why = reasons.Count == 0 ? null : string.Join("; ", reasons);
        return reasons.Count == 0;
    }

    private static Stats Disc(SiteFrame pad, double cx, double cy, double radius, double step, Celestial earth, out Dictionary<string, int> biomes)
    {
        var stats = new Stats();
        biomes = [];
        for (double y = -radius; y <= radius + 1e-9; y += step)
        for (double x = -radius; x <= radius + 1e-9; x += step)
        {
            if (x * x + y * y > radius * radius) continue;
            double3 direction = pad.ToCcf(new double3(cx + x, cy + y, 0)).Normalized();
            stats.Add(x, y, earth.GetTerrainHeightFromDirCcf(direction, true));
            string biome = Biome(earth, direction);
            biomes[biome] = biomes.GetValueOrDefault(biome) + 1;
        }
        return stats;
    }

    private static string Biome(Celestial earth, double3 directionCcf) => earth.Terrain.FindDominantBiome(directionCcf)?.Key ?? "none";

    private static string? Majority(Dictionary<string, int> counts) => counts.Count == 0 ? null : counts.MaxBy(kv => kv.Value).Key;

    private static JsonObject Counts(Dictionary<string, int> counts)
    {
        var json = new JsonObject();
        foreach (var (key, count) in counts.OrderByDescending(kv => kv.Value)) json[key] = count;
        return json;
    }

    /// <summary>Metres from each grid cell to the nearest cell under the sea (height below 0), by two chamfer passes.</summary>
    private static float[,] SeaDistance(double[,] height, int rows, int cols, double step)
    {
        var d = new float[rows, cols];
        const float inf = float.MaxValue / 4;
        float straight = (float)step, diagonal = (float)(step * Math.Sqrt(2));
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
            d[r, c] = height[r, c] < 0 ? 0 : inf;
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < cols; c++)
        {
            float v = d[r, c];
            if (c > 0) v = Math.Min(v, d[r, c - 1] + straight);
            if (r > 0)
            {
                v = Math.Min(v, d[r - 1, c] + straight);
                if (c > 0) v = Math.Min(v, d[r - 1, c - 1] + diagonal);
                if (c < cols - 1) v = Math.Min(v, d[r - 1, c + 1] + diagonal);
            }
            d[r, c] = v;
        }
        for (int r = rows - 1; r >= 0; r--)
        for (int c = cols - 1; c >= 0; c--)
        {
            float v = d[r, c];
            if (c < cols - 1) v = Math.Min(v, d[r, c + 1] + straight);
            if (r < rows - 1)
            {
                v = Math.Min(v, d[r + 1, c] + straight);
                if (c < cols - 1) v = Math.Min(v, d[r + 1, c + 1] + diagonal);
                if (c > 0) v = Math.Min(v, d[r + 1, c - 1] + diagonal);
            }
            d[r, c] = v;
        }
        return d;
    }

    private static List<(string Key, double3 Direction)> StockPadDirections(Celestial earth)
    {
        var pads = new List<(string, double3)>();
        foreach (var location in earth.BodyTemplate.Locations)
            if (location is LandmarkReference { IsLaunchPad: true } landmark && !LaunchComplexSystem.IsOurs(landmark.Key))
                pads.Add((landmark.Key, landmark.ForwardCcf));
        return pads;
    }

    private static double NearestPad(List<(string Key, double3 Direction)> pads, double3 direction, double radius, out string? name)
    {
        double best = double.PositiveInfinity;
        name = null;
        foreach (var (key, pad) in pads)
        {
            double distance = radius * Math.Acos(Math.Clamp(double3.Dot(pad, direction), -1, 1));
            if (distance < best)
            {
                best = distance;
                name = key;
            }
        }
        return best;
    }

    private static double NearestPad(Celestial earth, SiteFrame pad) =>
        NearestPad(StockPadDirections(earth), pad.ToCcf(default).Normalized(), earth.MeanRadius, out _);

    private static JsonArray StockPads(Celestial earth, SiteFrame pad)
    {
        double3 here = pad.ToCcf(default).Normalized();
        return new JsonArray(StockPadDirections(earth)
            .Select(p => (p.Key, Distance: earth.MeanRadius * Math.Acos(Math.Clamp(double3.Dot(p.Direction, here), -1, 1))))
            .OrderBy(p => p.Distance).Take(3)
            .Select(p => (JsonNode)new JsonObject { ["key"] = p.Key, ["distance"] = Math.Round(p.Distance) }).ToArray());
    }

    /// <summary>Height statistics and a least-squares plane over samples at (x, y) metres.</summary>
    private sealed class Stats
    {
        private double _sx, _sy, _sxx, _syy, _sxy, _sh, _sxh, _syh, _shh;
        private readonly List<(double X, double Y, double H)> _samples = [];

        public int Count { get; private set; }
        public double Min { get; private set; } = double.PositiveInfinity;
        public double Max { get; private set; } = double.NegativeInfinity;
        public double Range => Max - Min;
        public double Mean => _sh / Count;

        public void Add(double x, double y, double h)
        {
            Count++;
            _sx += x; _sy += y; _sxx += x * x; _syy += y * y; _sxy += x * y; _sh += h; _sxh += x * h; _syh += y * h; _shh += h * h;
            Min = Math.Min(Min, h);
            Max = Math.Max(Max, h);
            _samples.Add((x, y, h));
        }

        /// <summary>h = a + b x + c y.</summary>
        public (double A, double B, double C) Plane()
        {
            double n = Count;
            // Normal equations, solved by Cramer's rule.
            double[,] m = { { n, _sx, _sy }, { _sx, _sxx, _sxy }, { _sy, _sxy, _syy } };
            double[] v = { _sh, _sxh, _syh };
            double det = Det(m);
            if (Math.Abs(det) < 1e-9) return (Mean, 0, 0);
            double Solve(int column)
            {
                var k = (double[,])m.Clone();
                for (int i = 0; i < 3; i++) k[i, column] = v[i];
                return Det(k) / det;
            }
            return (Solve(0), Solve(1), Solve(2));
        }

        public double SlopeDegrees
        {
            get
            {
                var (_, b, c) = Plane();
                return Math.Atan(Math.Sqrt(b * b + c * c)) * 180 / Math.PI;
            }
        }

        public JsonObject ToJson(double radius, double step)
        {
            var (a, b, c) = Plane();
            double sumSquares = 0, worst = 0;
            foreach (var (x, y, h) in _samples)
            {
                double residual = h - (a + b * x + c * y);
                sumSquares += residual * residual;
                worst = Math.Max(worst, Math.Abs(residual));
            }
            double variance = Math.Max(0, _shh / Count - Mean * Mean);
            return new JsonObject
            {
                ["radius"] = radius,
                ["step"] = step,
                ["samples"] = Count,
                ["min"] = Math.Round(Min, 2),
                ["max"] = Math.Round(Max, 2),
                ["mean"] = Math.Round(Mean, 2),
                ["range"] = Math.Round(Range, 2),
                ["std"] = Math.Round(Math.Sqrt(variance), 2),
                ["slopeDegrees"] = Math.Round(SlopeDegrees, 3),
                ["slopePerKm"] = Math.Round(Math.Sqrt(b * b + c * c) * 1000, 2),
                ["downhillBearing"] = b == 0 && c == 0 ? null : Math.Round((90 - Math.Atan2(-c, -b) * 180 / Math.PI + 360) % 360),
                ["planeRms"] = Math.Round(Math.Sqrt(sumSquares / Count), 2),
                ["planeWorst"] = Math.Round(worst, 2),
            };
        }

        private static double Det(double[,] m) =>
            m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
    }

    private sealed class Candidate(double latitude, double longitude, Stats stats, float seaDistance, double padDistance, string? padName)
    {
        public double Latitude => latitude;
        public double Longitude => longitude;
        public Stats Stats => stats;
        public double PadDistance => padDistance;
        public string? Biome;
        public bool Passes;
        public string? Why;

        public JsonObject ToJson(double radius, double step) => new()
        {
            ["latitude"] = Math.Round(latitude, 5),
            ["longitude"] = Math.Round(longitude, 5),
            ["passes"] = Passes,
            ["why"] = Why,
            ["disc"] = stats.ToJson(radius, step),
            ["biome"] = Biome,
            ["seaDistance"] = seaDistance > 1e30f ? null : Math.Round(seaDistance),
            ["nearestPad"] = padName,
            ["nearestPadDistance"] = Math.Round(padDistance),
        };
    }
}
