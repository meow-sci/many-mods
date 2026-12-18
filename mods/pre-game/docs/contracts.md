---
type: Contract
title: Contracts of pre-game
description: The launch complex service and required Zoomies provider contract.
tags: [contracts, architecture, pre-game]
status: stable
---

# Rules

The complex and future missions use game-oriented contracts. Vehicles are named by the game's string IDs; calls are
main-thread only. Keep implementers, consumers and their documentation current together.

# Zoomies dependency

pre-game declares a required StarMap dependency on `zoomies`, importing its exported `MeowSci.Zoomies.Contracts` assembly.
Before startup it resolves `IZoomiesService`, registers its own Vehicles directory and uses `Rovers`, `Designs`, `Clock` and
`Cameras` from the provider. Cart controls use `IRoverService`; the build chooser and setup use `IRoverDesignService`.
Window arrangement and clock holds have one shared owner, with the actual camera viewport leases owned by each mod's own window code.

See [Zoomies contracts](../../zoomies/docs/contracts.md) for exact interfaces, part XML, startup, shared camera layout and clock holds.
The required dependency must be installed and enabled. Both packages keep their own save state and own their shipped files.

# Launch complex

```csharp
public enum PlatformPlace { AssemblyBuilding, Rolling, LaunchPad, Stopped }

public readonly record struct LaunchComplexStatus(
    PlatformPlace Place, string? VehicleId, float DistanceToPad, bool CanRoll, string? Obstacle);

/// Where a craft is between assembly and launch, and asking for its rollout.
public interface ILaunchComplexService
{
    LaunchComplexStatus Status { get; }
    bool TryRoll(PlatformPlace destination, out string? obstacle);   // AssemblyBuilding or LaunchPad
    bool TryVisit(string place);                                     // puts a free kitten there and gives control
    IReadOnlyList<string> Places { get; }
    event Action<string>? VehicleOnPlatform;                         // vehicle id; main thread
    event Action<string>? ArrivedAtPad;
    event Action<string>? LeftPlatform;                              // lifted off, or was recovered
}
```

Offered by the `launch-complex` system ([systems/launch-complex.md](systems/launch-complex.md)). `Obstacle` is one line for the player.
