using System;

namespace MeowSci.FloatyMcFloatface.Core;

/// <summary>One vantage point of the cabin view window: where its camera sits, what it looks at and its up, all in
/// the pod frame (+X nose, -Z towards the windows, +Z the floor; the stock interior's frame).</summary>
public readonly record struct CabinView(
    string Name,
    (double X, double Y, double Z) At,
    (double X, double Y, double Z) Look,
    (double X, double Y, double Z) Up);

/// <summary>
/// The cabin view's ten vantage points, numbered 1 to 10 in the window. Each sits in open cabin air: the seated
/// kittens' heads (seat A at y +0.42, seat B at y -0.42, both near x -0.45, z -0.475) fill much of the cabin behind
/// them, the instrument panel is past x +0.3, and the windows are on the -Z side. Game-free.
/// </summary>
public static class CabinViews
{
    /// <summary>The camera's vertical field of view, degrees: wide, the cabin is small.</summary>
    public const float FieldOfView = 80f;

    /// <summary>The view window's picture size, pixels.</summary>
    public const int Width = 720, Height = 450;

    private static readonly (double X, double Y, double Z) WindowsUp = (0.0, 0.0, -1.0);
    private static readonly (double X, double Y, double Z) NoseUp = (1.0, 0.0, 0.0);

    /// <summary>Round the cabin: the two windows, the instrument panel and under it, between and over the kittens'
    /// heads, the hatch, between their laps, and two corners. Chosen from in-game shots (docs/cabin-view.md).</summary>
    public static readonly CabinView[] All =
    [
        new("Window A", (0.15, 0.25, -0.40), (-0.45, -0.42, -0.475), WindowsUp),
        new("Window B", (0.15, -0.25, -0.40), (-0.45, 0.42, -0.475), WindowsUp),
        new("Instrument panel", (0.25, 0.0, -0.45), (-0.45, 0.0, -0.45), WindowsUp),
        new("Under the panel", (0.25, 0.0, -0.15), (-0.45, 0.0, -0.60), WindowsUp),
        new("Between the kittens", (-0.40, 0.0, -0.50), (0.30, 0.0, -0.40), WindowsUp),
        new("Over the shoulders", (-0.45, 0.0, -0.85), (0.30, 0.0, -0.20), WindowsUp),
        new("Hatch", (-0.10, 0.0, -0.85), (-0.10, 0.0, 0.0), NoseUp),
        new("Between the laps", (0.0, 0.0, 0.15), (-0.10, 0.0, -0.60), NoseUp),
        new("Low corner A", (0.10, 0.40, 0.0), (-0.30, -0.20, -0.50), WindowsUp),
        new("High corner B", (0.20, -0.25, -0.60), (-0.40, 0.25, -0.30), WindowsUp),
    ];

    public static int Count => All.Length;

    /// <summary><paramref name="index"/> wrapped into 0 to <see cref="Count"/> - 1 (the &lt; and &gt; buttons cycle).</summary>
    public static int Wrap(int index) => ((index % Count) + Count) % Count;

    /// <summary>The view numbered <paramref name="number"/> (1 to 10) as its index, or -1.</summary>
    public static int IndexOfNumber(int number) => number >= 1 && number <= Count ? number - 1 : -1;
}
