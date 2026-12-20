---
type: Contract
title: Contracts of ooo-launch-complex
description: The launch complex service and required OutOfOptions provider contract.
tags: [contracts, architecture, ooo-launch-complex]
status: stable
---

# Rules

The complex and future missions use game-oriented contracts. Vehicles are named by the game's string IDs; calls are
main-thread only. Keep implementers, consumers and their documentation current together.

# OutOfOptions dependency

ooo-launch-complex declares a required StarMap dependency on `ooo-rovers-core`, importing its exported `MeowSci.OutOfOptions.Contracts` assembly.
Before startup it resolves `IOutOfOptionsService` and uses `Rovers`, `Designs`, `Clock` and `Cameras` from the provider. Its three cart designs are native `OutOfOptionsPrebuilt` assets declared in the manifest. Cart controls use `IRoverService`; the build chooser and setup use `IRoverDesignService`.
Window arrangement and clock holds have one shared owner, with the actual camera viewport leases owned by each mod's own window code.

See [OutOfOptions contracts](../../ooo-rovers-core/docs/contracts.md) for exact interfaces, part XML, startup, shared camera layout and clock holds.
The core and official asset pack (`ooo-rovers`) must both be installed and enabled. The latter has no StarMap entry assembly, so the launch complex checks its enabled manifest entry before startup. Each package owns its shipped files; code packages retain their own save state.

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
