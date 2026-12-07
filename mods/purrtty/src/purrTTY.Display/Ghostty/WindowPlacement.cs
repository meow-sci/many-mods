using Brutal.Numerics;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// Where a 2D terminal window goes, in ImGui display units, worked out against the game window's
/// work area (the main viewport's <c>WorkPos</c>/<c>WorkSize</c>). Pure arithmetic, so it is
/// tested headlessly; <see cref="TerminalWindow"/> applies the result.
/// </summary>
/// <remarks>
/// With ImGui's multi-viewport support on, a window that reaches past the game window's edge is
/// moved into a platform window of its own, in front of the game. Every placement purrTTY makes
/// itself (saved geometry, a cascade, the default, a centred kFS editor) therefore ends inside the
/// work area; only the player dragging a window out takes it outside.
/// </remarks>
public static class WindowPlacement
{
    /// <summary>A new window's size when nothing else gives one.</summary>
    public static readonly float2 DefaultSize = new(880f, 520f);

    /// <summary>A new window's offset from the work area's top-left when nothing else gives one.</summary>
    public static readonly float2 DefaultOffset = new(60f, 60f);

    /// <summary>The smallest window a clamp leaves (or the whole work area, if that is smaller).</summary>
    public static readonly float2 MinimumSize = new(100f, 60f);

    /// <summary>
    /// <paramref name="pos"/>/<paramref name="size"/> moved and shrunk to lie inside the work area.
    /// An empty work area (not known yet) leaves them as they are.
    /// </summary>
    public static (float2 Pos, float2 Size) Clamp(float2 pos, float2 size, float2 workPos, float2 workSize)
    {
        if (workSize.X <= 0f || workSize.Y <= 0f)
        {
            return (pos, size);
        }

        float w = Math.Clamp(size.X, Math.Min(MinimumSize.X, workSize.X), workSize.X);
        float h = Math.Clamp(size.Y, Math.Min(MinimumSize.Y, workSize.Y), workSize.Y);
        float x = Math.Clamp(pos.X, workPos.X, Math.Max(workPos.X, workPos.X + workSize.X - w));
        float y = Math.Clamp(pos.Y, workPos.Y, Math.Max(workPos.Y, workPos.Y + workSize.Y - h));
        return (new float2(x, y), new float2(w, h));
    }

    /// <summary>
    /// The default geometry (<see cref="DefaultSize"/> at <see cref="DefaultOffset"/>), clamped:
    /// in a game window smaller than about 940 × 580 it shrinks or moves instead of popping out.
    /// </summary>
    public static (float2 Pos, float2 Size) Default(float2 workPos, float2 workSize)
        => Clamp(workPos + DefaultOffset, DefaultSize, workPos, workSize);

    /// <summary>
    /// A window <paramref name="fraction"/> of the work area's width and height (0.2 to 1), centred
    /// in it. The terminal's columns and rows follow from the size, as for any window.
    /// </summary>
    public static (float2 Pos, float2 Size) Centred(float fraction, float2 workPos, float2 workSize)
    {
        if (workSize.X <= 0f || workSize.Y <= 0f)
        {
            return (workPos + DefaultOffset, DefaultSize);
        }

        float f = Math.Clamp(fraction, 0.2f, 1f);
        var size = new float2(MathF.Floor(workSize.X * f), MathF.Floor(workSize.Y * f));
        var pos = new float2(
            MathF.Floor(workPos.X + (workSize.X - size.X) / 2f),
            MathF.Floor(workPos.Y + (workSize.Y - size.Y) / 2f));
        return Clamp(pos, size, workPos, workSize);
    }
}
