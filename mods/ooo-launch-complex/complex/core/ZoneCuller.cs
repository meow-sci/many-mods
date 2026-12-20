using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>A cell of one prop group: its places are <c>Places[Start .. Start + Count]</c>, all within the sphere.</summary>
public readonly record struct PropCell(int Group, int Start, int Count, Vector3 Centre, float Radius, float Distance);

/// <summary>A prop place sorted into its cell; <see cref="Source"/> is its index in the group's places of the scene.</summary>
public readonly record struct CellPlace(Vector3 Position, float Yaw, float Scale, int Source);

/// <summary>
/// What of the site to draw for one view (docs/complex/integration.md "Drawing"): nothing from over
/// <see cref="SiteRange"/>; pieces by their sphere against the frustum and by their own draw distance, a zone's
/// pieces skipped together when the zone's sphere fails; props in cells of <see cref="CellSize"/> metres, kept until the
/// camera moves <see cref="MoveTolerance"/> metres or turns. A piece is kept exactly when its own sphere passes; a prop
/// cell when any of its places might. Built once per scene; <see cref="Cull"/> allocates nothing.
/// </summary>
public sealed class ZoneCuller
{
    public const float SiteRange = 60_000;
    public const float CellSize = 12;
    public const float MoveTolerance = 2;
    private const float Margin = 0.01f;            // metres added to built spheres against rounding

    private readonly Vector3[] _centre;
    private readonly float[] _radius, _distance;
    private readonly bool[] _moving;
    private readonly int[] _movingPieces;
    private readonly Zone[] _zones;
    private readonly int[] _zonePieces;
    private readonly PropCell[] _cells;
    private readonly CellPlace[] _places;
    private readonly int[] _visiblePieces, _visibleCells;
    private int _pieceCount, _cellCount;
    private bool _cellsValid;
    private Vector3 _cellCamera, _cellForward;

    public ZoneCuller(SceneFile scene)
    {
        int n = scene.Pieces.Count;
        _centre = new Vector3[n];
        _radius = new float[n];
        _distance = new float[n];
        _moving = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var piece = scene.Pieces[i];
            _centre[i] = piece.SphereCentre;
            _radius[i] = piece.SphereRadius;
            _distance[i] = piece.Distance;
            _moving[i] = piece.Moves != null;
        }
        _movingPieces = Enumerable.Range(0, n).Where(i => _moving[i]).ToArray();

        var zones = new List<Zone>();
        var zonePieces = new List<int>();
        foreach (var group in Enumerable.Range(0, n).Where(i => !_moving[i]).GroupBy(i => scene.Pieces[i].Zone, StringComparer.Ordinal))
        {
            int[] members = group.ToArray();
            var (centre, radius) = Bound(members.Select(i => (_centre[i], _radius[i])));
            zones.Add(new Zone(centre, radius, members.Max(i => _distance[i]), zonePieces.Count, members.Length));
            zonePieces.AddRange(members);
        }
        _zones = zones.ToArray();
        _zonePieces = zonePieces.ToArray();

        var cells = new List<PropCell>();
        var places = new List<CellPlace>();
        for (int g = 0; g < scene.Props.Count; g++)
        {
            var group = scene.Props[g];
            var order = Enumerable.Range(0, group.Places.Length)
                .OrderBy(i => Key(group.Places[i].Position)).ToArray();
            for (int start = 0; start < order.Length;)
            {
                long key = Key(group.Places[order[start]].Position);
                int end = start;
                while (end < order.Length && Key(group.Places[order[end]].Position) == key) end++;
                int first = places.Count;
                for (int k = start; k < end; k++)
                {
                    var place = group.Places[order[k]];
                    places.Add(new CellPlace(place.Position, place.Yaw, place.Scale, order[k]));
                }
                var (centre, radius) = Bound(places.Skip(first).Select(p => (p.Position, group.Sphere * p.Scale)));
                cells.Add(new PropCell(g, first, end - start, centre, radius, group.Distance));
                start = end;
            }
        }
        _cells = cells.ToArray();
        _places = places.ToArray();
        _visiblePieces = new int[n];
        _visibleCells = new int[_cells.Length];
    }

    /// <summary>Indices into the scene's pieces kept by the last <see cref="Cull"/>.</summary>
    public ReadOnlySpan<int> Pieces => _visiblePieces.AsSpan(0, _pieceCount);

    /// <summary>Indices into <see cref="AllCells"/> kept by the last <see cref="Cull"/>.</summary>
    public ReadOnlySpan<int> Cells => _visibleCells.AsSpan(0, _cellCount);

    public ReadOnlySpan<PropCell> AllCells => _cells;

    public ReadOnlySpan<CellPlace> Places => _places;

    public Vector3 PieceCentre(int piece) => _centre[piece];

    /// <summary>Whether the last cull kept the prop cells of an earlier one because the camera hardly moved.</summary>
    public bool PropCellsReused { get; private set; }

    /// <summary>Puts the sphere of a moving piece (one with "moves") at its current place.</summary>
    public void MovePiece(int piece, Vector3 sphereCentre)
    {
        if ((uint)piece >= (uint)_moving.Length || !_moving[piece])
            throw new ArgumentException($"piece {piece} does not move", nameof(piece));
        _centre[piece] = sphereCentre;
    }

    /// <summary>Culls for a camera at <paramref name="camera"/> looking along <paramref name="forward"/>, both in the site frame.</summary>
    public void Cull(Vector3 camera, Vector3 forward, ReadOnlySpan<Plane> frustum)
    {
        _pieceCount = 0;
        if (!(camera.Length() <= SiteRange))
        {
            _cellCount = 0;
            _cellsValid = false;
            PropCellsReused = false;
            return;
        }

        foreach (var zone in _zones)
        {
            if (!Keeps(frustum, camera, zone.Centre, zone.Radius, zone.Distance)) continue;
            for (int k = zone.Start; k < zone.Start + zone.Count; k++)
            {
                int i = _zonePieces[k];
                if (Keeps(frustum, camera, _centre[i], _radius[i], _distance[i])) _visiblePieces[_pieceCount++] = i;
            }
        }
        foreach (int i in _movingPieces)
            if (Keeps(frustum, camera, _centre[i], _radius[i], _distance[i])) _visiblePieces[_pieceCount++] = i;

        if (_cellsValid && Vector3.DistanceSquared(camera, _cellCamera) < MoveTolerance * MoveTolerance
            && Vector3.Dot(forward, _cellForward) >= 1 - 1e-6f)
        {
            PropCellsReused = true;
            return;
        }
        PropCellsReused = false;
        _cellsValid = true;
        _cellCamera = camera;
        _cellForward = forward;
        _cellCount = 0;
        for (int c = 0; c < _cells.Length; c++)
        {
            ref readonly var cell = ref _cells[c];
            if (Keeps(frustum, camera, cell.Centre, cell.Radius, cell.Distance)) _visibleCells[_cellCount++] = c;
        }
    }

    private static bool Keeps(ReadOnlySpan<Plane> frustum, Vector3 camera, Vector3 centre, float radius, float distance)
    {
        if (Vector3.Distance(camera, centre) - radius > distance) return false;
        foreach (var plane in frustum)
            if (Plane.DotCoordinate(plane, centre) < -radius) return false;
        return true;
    }

    private static long Key(Vector3 position) =>
        ((long)MathF.Floor(position.X / CellSize) << 32) + (long)MathF.Floor(position.Y / CellSize);

    /// <summary>A sphere around spheres: the middle of their box, out to the farthest edge.</summary>
    private static (Vector3 Centre, float Radius) Bound(IEnumerable<(Vector3 Centre, float Radius)> spheres)
    {
        var list = spheres.ToList();
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var (c, r) in list)
        {
            min = Vector3.Min(min, c - new Vector3(r));
            max = Vector3.Max(max, c + new Vector3(r));
        }
        var centre = (min + max) / 2;
        float radius = 0;
        foreach (var (c, r) in list) radius = MathF.Max(radius, Vector3.Distance(centre, c) + r);
        return (centre, radius + Margin);
    }

    private readonly record struct Zone(Vector3 Centre, float Radius, float Distance, int Start, int Count);
}
