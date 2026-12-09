using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>A vessel's hull as rays from the side met it: the samples, and for each the (sub-)part it hit and where.</summary>
internal sealed class HullScan
{
    public readonly List<HullSample> Samples = new();

    /// <summary>The (sub-)part each sample is on.</summary>
    public readonly List<Part> Parts = new();

    /// <summary>Each sample's position and normal in its part's local frame (what a placed logo stores).</summary>
    public readonly List<(double3 Position, double3 Normal)> Local = new();

    /// <summary>Distance between neighbouring rays, metres.</summary>
    public double Spacing;

    /// <summary>Rays cast.</summary>
    public int Rays;
}

/// <summary>
/// Samples a craft's hull: from several directions round its long axis, a grid of parallel rays perpendicular
/// to the axis, each meeting the first surface in its way. A view sees a cylinder side-on, so the samples are spread
/// over the hull about evenly by area (its top and bottom faces are not sampled). In each grid row, a run of
/// neighbouring hits on the same part with no jump in depth is one body (the core, a booster) as that view saw it, and
/// half the run's width is that body's radius. Runs narrower than <see cref="MinBodyRadius"/> (pipes, struts,
/// antennas) are left out. Everything is in the craft's assembly frame. Game thread only.
/// </summary>
internal static class HullSampler
{
    /// <summary>Views and ray budget for measuring coverage (the grid spacing grows on a big craft to stay in budget).</summary>
    public const int Views = 12, MaxRays = 24000;

    /// <summary>Views and ray budget for planning Influencer logos: coarser, as it runs at launch.</summary>
    public const int PlanViews = 8, PlanRays = 6000;

    /// <summary>Bodies thinner than this (radius, metres) are not hull: pipes, struts and antennas.</summary>
    public const double MinBodyRadius = 0.2;

    private static readonly double4x4 Identity = double4x4.Identity;

    public static HullScan Scan(PartTree parts, VesselAxes axes, int views = Views, int maxRays = MaxRays)
    {
        var scan = new HullScan();
        var width = 2.0 * axes.Radius;
        var length = axes.Length;
        var spacing = Math.Max(0.05, Math.Sqrt(views * width * length / maxRays));
        var columns = Math.Max(1, (int)Math.Ceiling(width / spacing));
        var rows = Math.Max(1, (int)Math.Ceiling(length / spacing));
        scan.Spacing = spacing;
        var standOff = axes.Radius * 2.0 + 5.0;
        // Depth jumps larger than this split runs: the core seen past a booster in front of it.
        var jump = Math.Max(3.0 * spacing, 0.5);

        var runPart = new Part?[columns];
        var runDistance = new double[columns];
        var runLocal = new (double3, double3)[columns];
        var runHitPart = new Part?[columns];
        for (var view = 0; view < views; view++)
        {
            var angle = 2.0 * Math.PI * view / views;
            var radial = axes.CrossA * Math.Cos(angle) + axes.CrossB * Math.Sin(angle);
            var lateral = double3.Cross(axes.LongAxis, radial);
            for (var row = 0; row < rows; row++)
            {
                var along = -0.5 * length + (row + 0.5) * length / rows;
                for (var column = 0; column < columns; column++)
                {
                    var offset = -0.5 * width + (column + 0.5) * width / columns;
                    var origin = axes.Centre + axes.LongAxis * along + lateral * offset + radial * standOff;
                    scan.Rays++;
                    if (PartRaycast.TryHitParts(parts.Parts, in Identity, new Ray(origin, -radial), standOff * 2.0,
                            out var hit, out var position, out var normal, out var distance))
                    {
                        runHitPart[column] = hit;
                        runPart[column] = Whole(hit);
                        runDistance[column] = distance;
                        runLocal[column] = (position, normal);
                    }
                    else
                    {
                        runHitPart[column] = runPart[column] = null;
                    }
                }
                AddRuns(scan, columns, spacing, jump, runPart, runHitPart, runDistance, runLocal);
            }
        }
        return scan;
    }

    private static void AddRuns(HullScan scan, int columns, double spacing, double jump, Part?[] runPart,
        Part?[] runHitPart, double[] runDistance, (double3 Position, double3 Normal)[] runLocal)
    {
        var start = 0;
        for (var column = 1; column <= columns; column++)
        {
            var ends = column == columns || runPart[column] == null || runPart[column] != runPart[column - 1]
                       || Math.Abs(runDistance[column] - runDistance[column - 1]) > jump;
            if (!ends)
                continue;
            if (runPart[start] != null)
            {
                var count = column - start;
                var radius = 0.5 * count * spacing;
                if (radius >= MinBodyRadius)
                {
                    var middle = start + 0.5 * (count - 1);
                    for (var i = start; i < column; i++)
                    {
                        var part = runHitPart[i]!;
                        var (position, normal) = runLocal[i];
                        if (!DecalFrame.TryToEgo(position, normal, double3.Zero, part.MatrixAsmb2Ego(in Identity),
                                out var positionAsmb, out var normalAsmb, out _))
                            continue;
                        var centrality = count <= 1 ? 0.0 : Math.Abs(i - middle) / (0.5 * count);
                        scan.Samples.Add(new HullSample(ToVec(positionAsmb), ToVec(normalAsmb), radius, centrality));
                        scan.Parts.Add(part);
                        scan.Local.Add((position, normal));
                    }
                }
            }
            start = column;
        }
    }

    /// <summary>The whole part a sub-part belongs to (runs split where the whole part changes).</summary>
    public static Part Whole(Part part)
    {
        while (part.PartParent is { } parent)
            part = parent;
        return part;
    }

    /// <summary>A placed logo's projection box in the craft's assembly frame (<paramref name="partToAsmb"/> is its part's).</summary>
    public static bool TryBox(PlacedLogo logo, in double4x4 partToAsmb, out LogoBox box)
    {
        box = default;
        if (!DecalFrame.TryToEgo(logo.Position, logo.Normal, logo.Up, in partToAsmb, out var position, out var normal,
                out var up))
            return false;
        box = new LogoBox(ToVec(position), ToVec(normal), ToVec(up), logo.RollDeg, logo.Width, logo.Height, logo.Depth);
        return true;
    }

    public static Vec3 ToVec(double3 v) => new(v.X, v.Y, v.Z);

    public static double3 ToDouble3(Vec3 v) => new(v.X, v.Y, v.Z);
}
