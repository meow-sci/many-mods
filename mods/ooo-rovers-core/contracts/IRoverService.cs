using System;

namespace MeowSci.OutOfOptions.Contracts;

/// <summary>What the rest of the mod may know and ask about ground vehicles. Vehicles are named by the game's id.</summary>
public interface IRoverService
{
    bool IsRover(string vehicleId);

    bool TryGetStatus(string vehicleId, out RoverStatus status);

    /// <summary>Returns the number of rovers, which may be more than fit in <paramref name="destination"/>.</summary>
    int CopyRoverIds(Span<string?> destination);

    bool TrySetPower(string vehicleId, RoverPower power);

    /// <summary>Raised on the main thread.</summary>
    event Action<string>? Parked;

    /// <summary>Raised on the main thread.</summary>
    event Action<string>? StartedMoving;
}
