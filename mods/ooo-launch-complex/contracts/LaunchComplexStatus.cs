namespace MeowSci.OutOfOptions.LaunchComplex.Contracts;

/// <summary>
/// What a player or a mission can see of the launch complex: where the platform is, the craft standing on it (the
/// game's vehicle id, null when empty), how far it has to the pad, and whether it can roll now or, in one line, why not.
/// </summary>
public readonly record struct LaunchComplexStatus(
    PlatformPlace Place, string? VehicleId, float DistanceToPad, bool CanRoll, string? Obstacle);
