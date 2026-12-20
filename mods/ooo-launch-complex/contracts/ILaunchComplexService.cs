using System;
using System.Collections.Generic;

namespace MeowSci.OutOfOptions.LaunchComplex.Contracts;

/// <summary>Where a craft is between assembly and launch, and asking for its rollout. Main thread only.</summary>
public interface ILaunchComplexService
{
    LaunchComplexStatus Status { get; }

    /// <summary>Sends the platform to <see cref="PlatformPlace.AssemblyBuilding"/> or <see cref="PlatformPlace.LaunchPad"/>; false with one line for the player when it cannot go.</summary>
    bool TryRoll(PlatformPlace destination, out string? obstacle);

    /// <summary>Puts a free kitten at one of <see cref="Places"/> and gives control.</summary>
    bool TryVisit(string place);

    /// <summary>The ids of the places a kitten can visit.</summary>
    IReadOnlyList<string> Places { get; }

    /// <summary>A craft was put on the platform (vehicle id). Raised on the main thread.</summary>
    event Action<string>? VehicleOnPlatform;

    /// <summary>The platform arrived at the pad with this craft on it. Raised on the main thread.</summary>
    event Action<string>? ArrivedAtPad;

    /// <summary>The craft lifted off from the platform or was recovered. Raised on the main thread.</summary>
    event Action<string>? LeftPlatform;
}
