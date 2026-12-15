---
type: Contract
title: Contracts between pre-game systems
description: The interfaces and records systems offer each other, and the rules that keep them replaceable by the game.
tags: [contracts, architecture, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: draft
---

# Rules

1. A contract describes what a player or a mission can see or ask. It must be answerable by an adapter over a future
   game feature.
2. Vehicles are named by the game's vehicle id (`string`). No contract hands out game objects or internal state.
3. Calls are main-thread only, cheap enough to make every frame, and allocate nothing unless they return a new list.
4. Reading from a system that is off returns "no" or `null`; it never throws.
5. Changing a contract changes its page here and every provider in the same commit.

# Shape

```csharp
namespace MeowSci.PreGame.Contracts;

public enum SystemState { Stopped, Running, Unavailable }

public interface ISystem
{
    string Id { get; }                  // "rovers"
    string Title { get; }               // "Rovers"
    SystemState State { get; }
    string? Problem { get; }            // one line for the player when Unavailable
    void Start();                       // throws on failure; the host rolls back with Stop()
    void Stop();                        // undoes every patch and registration; safe to call twice
}

/// Finds contracts. The only way one system reaches another.
public interface IContractRegistry
{
    void Offer<T>(T implementation) where T : class;
    void Withdraw<T>(T implementation) where T : class;
    T? Find<T>() where T : class;       // null when the system is off
}

public enum RoverPower { Off, On }

public readonly record struct RoverStatus(
    string VehicleId, RoverPower Power, bool Moving, bool WheelsOnGround, int WheelCount, int WheelsTouching,
    float GroundSpeed, double DistanceDriven, float BatteryFraction, string? SurfaceBody);

/// What the rest of the mod may know and ask about ground vehicles.
public interface IRoverService
{
    bool IsRover(string vehicleId);
    bool TryGetStatus(string vehicleId, out RoverStatus status);
    int CopyRoverIds(Span<string?> destination);             // returns the number of rovers
    bool TrySetPower(string vehicleId, RoverPower power);
    event Action<string>? Parked;                            // main thread
    event Action<string>? StartedMoving;
}

/// For simulations that need short steps for a while. The player's chosen time compression stays as it is; the clock
/// just runs no faster than this until the hold is disposed, then returns to the chosen speed by itself.
public interface IClockPace
{
    IClockHold Hold(string reason);
    double? Current { get; }                                 // game seconds per real second, null when nobody holds
    string? Reason { get; }
}

public interface IClockHold : IDisposable
{
    double MaximumPace { get; set; }                         // infinity: no hold for now
}
```

`MaximumPace` must be above 0: zero, a negative value or NaN throws. Values below 0.1 game seconds per real second are
raised to 0.1, so no system can freeze the clock.

`IClockPace` is owned by the entry project: several systems may need it, and the lowest pace wins.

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
