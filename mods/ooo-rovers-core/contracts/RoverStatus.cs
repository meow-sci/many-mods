namespace MeowSci.OutOfOptions.Contracts;

/// <summary>What a player or a mission can see of one rover.</summary>
public readonly record struct RoverStatus(
    string VehicleId, RoverPower Power, bool Moving, bool WheelsOnGround, int WheelCount, int WheelsTouching,
    float GroundSpeed, double DistanceDriven, float BatteryFraction, string? SurfaceBody);
