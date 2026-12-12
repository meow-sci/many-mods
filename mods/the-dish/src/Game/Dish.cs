using System;
using Brutal.Numerics;
using KSA;
using MeowSci.TheDish.Core;

namespace MeowSci.TheDish.Game;

/// <summary>What a tracking dish is looking at.</summary>
internal enum DishTarget
{
    /// <summary>Nothing: no link yet, or the link is with the pad it stands on. It stays where it is.</summary>
    None,

    /// <summary>The next hop of this vessel's own route to a ground station.</summary>
    Home,

    /// <summary>A craft whose signal goes through this vessel.</summary>
    Relayed,
}

/// <summary>
/// One Dish part in the world: the player's choice, the motors, and the part's sub-parts. <see cref="DishController"/>
/// owns and updates it on the main thread, between physics steps.
/// </summary>
internal sealed class Dish
{
    /// <summary>The full-size telescope, and the same one 2 m across.</summary>
    public const string PartId = "TheDish_Prefab_ParkesTelescope";
    public const string SmallPartId = "TheDish_Prefab_ParkesTelescopeSmall";
    public const string SubPartPrefix = "TheDish_Subpart_";

    /// <summary>Below this much turning the drawn pose is left alone (the game's solar trackers use the same).</summary>
    private const double RepairAngle = 0.0005;

    /// <summary>Colliders and bounds follow while turning only this often (real time) and after this much turning.</summary>
    private const double ShapeSeconds = 1.0;
    private const double ShapeAngle = 1.0 * DishPointing.DegreesToRadians;

    private readonly Part?[] _elevated = new Part?[4];
    private Part? _turret;
    private int _turretIndex;
    private double3 _pivot;
    private DishAngles _posed;
    private DishAngles _shaped;
    private DishAngles _woke;
    private double _shapeAge;

    /// <summary>A craft parked on or against the dish is woken after this much turning (5 cm at the rim).</summary>
    private const double WakeAngle = 0.1 * DishPointing.DegreesToRadians;

    public Dish(Part part) => Part = part;

    public Part Part { get; }

    /// <summary>Whether a part is a Dish of either size.</summary>
    public static bool Is(Part part) => part.Template.Id is PartId or SmallPartId;

    /// <summary>
    /// A Dish part's size against the full-size one. The small part places its sub-parts scaled, and a saved part may
    /// have a scale of its own; the first sub-part, the tower, has both.
    /// </summary>
    public static double SizeOf(Part part) => new ScaleFactors(part.SubParts[0].ScaleTotal).Scale;

    /// <summary>The vessel it is on, as of the last update.</summary>
    public Vehicle Vehicle = null!;

    /// <summary>Its number among that vessel's dishes, in part-tree order.</summary>
    public int Index;

    /// <summary>The controller's scan that last found it; older means the part is gone.</summary>
    public long Seen;

    public DishMode Mode = DishMode.Track;

    /// <summary>Where Manual holds it.</summary>
    public DishAngles Manual;

    public DishDrive Drive;
    public FlightStow Stow;

    /// <summary>Simulation time of the last update; NaN before the first.</summary>
    public double UpdatedAt = double.NaN;

    /// <summary>Until this controller frame the first pose is taken at once, not turned to: the vessel came from a save.</summary>
    public long SnapUntilFrame;

    public DishTarget Target;

    /// <summary>The target's name (an id the game holds, never built here), or null.</summary>
    public string? TargetName;

    /// <summary>Where the target is, without the mount's limit. Meaningful when <see cref="Target"/> is not None.</summary>
    public DishAngles TargetAngles;

    /// <summary>The craft a relaying dish picked, looked for a few times a second.</summary>
    public Vehicle? RelayedCraft;

    /// <summary>The pose last given to the sub-parts.</summary>
    public DishAngles Posed => _posed;

    public bool OnTarget => Target != DishTarget.None && DishPointing.Separation(Drive.Angles, TargetAngles) < 0.005;

    public bool BelowLimit => Target != DishTarget.None && !DishPointing.WithinLimit(TargetAngles);

    /// <summary>Finds the moving sub-parts by template; false when the part does not have them.</summary>
    public bool Bind()
    {
        var subParts = Part.SubParts;
        if (_turret != null && _turretIndex < subParts.Length && ReferenceEquals(subParts[_turretIndex], _turret)) return true;
        _turret = null;
        Array.Clear(_elevated);
        int elevated = 0;
        for (int i = 0; i < subParts.Length; i++)
        {
            Part sub = subParts[i];
            string id = sub.Template.Id;
            if (!id.StartsWith(SubPartPrefix, StringComparison.Ordinal)) continue;
            switch (id.AsSpan(SubPartPrefix.Length))
            {
                case "Turret":
                    _turret = sub;
                    _turretIndex = i;
                    break;
                case "Hub":
                    _pivot = sub.PositionParentAsmbSafe;
                    _elevated[elevated++] = sub;
                    break;
                case "Reflector" or "BackStructure" or "FocusCabin" or "FocusCabinSmall": _elevated[elevated++] = sub; break;
            }
        }
        // A freshly built part is drawn in the template's pose, the zenith.
        _posed = _shaped = _woke = default;
        return _turret != null && elevated == _elevated.Length;
    }

    /// <summary>
    /// Turns the sub-parts to the motors' angles when they moved enough to see; <paramref name="dtPlayer"/> paces the
    /// slower refresh of colliders and bounds. True when the colliders moved enough for a craft resting on them to notice.
    /// </summary>
    public bool ApplyPose(double dtPlayer)
    {
        _shapeAge += dtPlayer;
        DishAngles wanted = Drive.Angles;
        // Compared by axis, not by boresight: at the zenith the turret still turns.
        if (Math.Abs(DishPointing.ShortestTurn(_posed.Azimuth, wanted.Azimuth)) > RepairAngle
            || Math.Abs(wanted.Zenith - _posed.Zenith) > RepairAngle
            || (!Drive.IsMoving && _posed != wanted))
            Pose(wanted);

        if (_shaped == _posed) return false;
        if (!Drive.IsMoving || (_shapeAge >= ShapeSeconds
                && (DishPointing.Separation(_shaped, _posed) > ShapeAngle
                    || Math.Abs(DishPointing.ShortestTurn(_shaped.Azimuth, _posed.Azimuth)) > ShapeAngle)))
            RefreshShape();
        if (DishPointing.Separation(_woke, _shaped) < WakeAngle
            && Math.Abs(DishPointing.ShortestTurn(_woke.Azimuth, _shaped.Azimuth)) < WakeAngle) return false;
        _woke = _shaped;
        return true;
    }

    /// <summary>Back to the template's pose at once (the vehicle editor edits and measures that one).</summary>
    public void ResetPose()
    {
        if (_posed == default && _shaped == default) return;
        Pose(default);
        RefreshShape();
    }

    /// <summary>
    /// Always from the authored ("Safe") pose: the elevation about part Y through the axis for everything above the
    /// turret, then the azimuth about part X for all of it.
    /// </summary>
    private void Pose(DishAngles angles)
    {
        doubleQuat elevation = doubleQuat.CreateFromAxisAngle(double3.UnitY, angles.Zenith);
        doubleQuat azimuth = doubleQuat.CreateFromAxisAngle(double3.UnitX, angles.Azimuth);
        doubleQuat both = doubleQuat.Concatenate(elevation, azimuth);
        Part turret = _turret!;
        turret.PositionParentAsmb = turret.PositionParentAsmbSafe.Transform(azimuth);
        turret.Asmb2ParentAsmb = doubleQuat.Concatenate(turret.Asmb2ParentAsmbSafe, azimuth);
        for (int i = 0; i < _elevated.Length; i++)
        {
            Part sub = _elevated[i]!;
            sub.PositionParentAsmb =
                ((sub.PositionParentAsmbSafe - _pivot).Transform(elevation) + _pivot).Transform(azimuth);
            sub.Asmb2ParentAsmb = doubleQuat.Concatenate(sub.Asmb2ParentAsmbSafe, both);
        }
        _posed = angles;
    }

    private void RefreshShape()
    {
        Part.UpdateBounds();
        Span<ColliderModule> colliders = Part.SubtreeModules.Get<ColliderModule>();
        for (int i = 0; i < colliders.Length; i++) colliders[i].NeedsColliderUpdate = true;
        _shaped = _posed;
        _shapeAge = 0.0;
    }

    /// <summary>The boresight as the sub-part that carries the dish face is really posed, in the vessel's frame
    /// (a read-back for tests: it goes through the game's own matrices).</summary>
    public double3 DrawnBoresight()
    {
        for (int i = 0; i < _elevated.Length; i++)
        {
            if (_elevated[i] is { } sub && sub.Template.Id == SubPartPrefix + "Reflector")
                return double3.UnitX.Transform(sub.Asmb2VehicleAsmb);
        }
        return default;
    }

    /// <summary>The moving sub-parts, turret first (for tests).</summary>
    public ReadOnlySpan<Part?> Elevated => _elevated;

    public Part? Turret => _turret;
}
