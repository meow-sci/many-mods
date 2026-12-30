namespace MeowSci.SurfaceMarks;

// Keep the cell coordinates independent of the consumer's storage and body filter.
public readonly record struct MarkCell(long X, long Y, long Z)
{
    public static MarkCell At(Point p, double width) =>
        new((long)Math.Floor(p.X / width), (long)Math.Floor(p.Y / width), (long)Math.Floor(p.Z / width));

    // For a search radius up to half a cell, the eight corners cover every candidate.
    public static MarkCell SearchStart(Point p, double width)
    {
        double half = width * .5;
        return At(new Point(p.X - half, p.Y - half, p.Z - half), width);
    }

    public MarkCell Corner(int index) =>
        new(X + (index >> 2), Y + ((index >> 1) & 1), Z + (index & 1));
}
