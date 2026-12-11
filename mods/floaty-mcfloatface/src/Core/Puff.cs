using System;

namespace MeowSci.FloatyMcFloatface.Core;

/// <summary>A way the window's RCS buttons push the vessel, as the seated kittens see it.</summary>
public enum PuffDirection
{
    Forward,
    Back,
    Up,
    Down,
    Left,
    Right,
}

/// <summary>
/// The RCS puff buttons' directions, game-free. A kitten in a Floaty seat faces the nose (+X in the pod frame) with
/// its head towards the windows (-Z), so its right is +Y (<see cref="CabinLayout"/>, the seat transforms). A puff
/// <em>moves the vessel</em> that way; what floats in the cabin keeps going and so drifts the other way.
/// </summary>
public static class Puff
{
    /// <summary>The window's button order: each column an opposite pair (top row, then bottom row).</summary>
    public static readonly PuffDirection[] ButtonOrder =
    [
        PuffDirection.Forward, PuffDirection.Up, PuffDirection.Left,
        PuffDirection.Back, PuffDirection.Down, PuffDirection.Right,
    ];

    /// <summary>The direction as a unit vector in the pod frame.</summary>
    public static (double X, double Y, double Z) PodVector(PuffDirection direction) => direction switch
    {
        PuffDirection.Forward => (1, 0, 0),
        PuffDirection.Back => (-1, 0, 0),
        PuffDirection.Up => (0, 0, -1),
        PuffDirection.Down => (0, 0, 1),
        PuffDirection.Right => (0, 1, 0),
        PuffDirection.Left => (0, -1, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    /// <summary>The axis (0 X, 1 Y, 2 Z) a vector lies closest to, and which way along it (+1 or -1).</summary>
    public static (int Axis, int Sign) DominantAxis(double x, double y, double z)
    {
        double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
        if (ax >= ay && ax >= az)
            return (0, x >= 0 ? 1 : -1);
        if (ay >= az)
            return (1, y >= 0 ? 1 : -1);
        return (2, z >= 0 ? 1 : -1);
    }

    /// <summary>The button label.</summary>
    public static string Label(PuffDirection direction) => direction switch
    {
        PuffDirection.Forward => "FORWARD",
        PuffDirection.Back => "BACK",
        PuffDirection.Up => "UP",
        PuffDirection.Down => "DOWN",
        PuffDirection.Left => "LEFT",
        PuffDirection.Right => "RIGHT",
        _ => "?",
    };

    /// <summary>Parses forward, back (or backward), up, down, left or right, any case.</summary>
    public static bool TryParse(string? text, out PuffDirection direction)
    {
        direction = PuffDirection.Forward;
        switch (text?.Trim().ToLowerInvariant())
        {
            case "forward": direction = PuffDirection.Forward; return true;
            case "back": case "backward": direction = PuffDirection.Back; return true;
            case "up": direction = PuffDirection.Up; return true;
            case "down": direction = PuffDirection.Down; return true;
            case "left": direction = PuffDirection.Left; return true;
            case "right": direction = PuffDirection.Right; return true;
            default: return false;
        }
    }
}
