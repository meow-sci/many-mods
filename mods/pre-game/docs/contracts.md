---
type: Contract
title: Contracts of pre-game
description: The interfaces systems offer each other, the part XML that asset-only mods build on, and the rules for both.
tags: [contracts, architecture, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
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

public readonly record struct RoverDesignChoice(string Name, string? Obstacle);

/// Ready-made rover designs and the setup controls for a vehicle being built in the editor.
public interface IRoverDesignService
{
    IReadOnlyList<RoverDesignChoice> Designs();
    bool TryLoad(string name, out string message);
    void OpenSetup();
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

`IRoverService` is offered by the rovers system while it runs (`rovers/game/RoverService.cs`) and withdrawn when it stops;
its events are raised on the main thread from the drive frame, `Moving` above 0.05 m/s.

`IRoverDesignService` is offered and withdrawn by the same system. The launch complex asks for the list only when the
build chooser opens. The rover system reports designs with missing parts, loads a selected ready-made design into the
open native editor and can show the existing rover setup window. Loading replaces the focused assembly using the game's
editor history. The contract has no game types, and the chooser can still start a blank or saved craft when this service
is unavailable.

`IClockPace` is owned by the entry project: several systems may need it, and the lowest pace wins.

## Camera window layout

The entry project also offers one game-free `CameraLayout` to coordinate the site's preset cameras and rover inspection
cameras. Both systems register their own window instance, preferred local slot, normal size and measured screen bounds after claiming a game
viewport. The layout knows only screen rectangles and window identities. It releases entries when their owning system closes
the window; it never claims a viewport or reads a game type. Each system still independently owns its actual camera leases.
The layout places new windows around the existing bounds and the two HUDs. Reopening a free local slot uses its preferred position
again if there is room. The layout remembers manual changes and schedules a new
placement for both systems when the player asks to arrange or reset. Reset restores normal sizes, while arrange keeps the
current sizes where they fit the viewport work area.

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

# The part data line

The second contract of this mod is with people who make parts. KSA is meant to be extended by asset-only mods: XML, meshes and
textures. Once a system's code is installed, new parts for it load the same way and just work (AGENTS.md, article 10).

| Data, in the part's own XML | Code, in the system |
|---|---|
| What the part is: one element of ours in its `<Components>` (`PreGameWheel`, `PreGameMotor`, ...) | What such a part can do, the same for every part with that element |
| Every number that makes it differ from others: size, stiffness, torque, travel, grip | Laws and limits shared by all: the solver, soil, the allowed range of each number |
| Mesh, textures, colliders, connectors, mass, editor tags: the game's own XML | Nothing about looks, except moving the sub-parts the data names |
| Which sub-parts move: their `Key` (`Wheel` turns) | How they move |

1. No part id in code, other than in tests, samples and ready-made craft. What a part is comes from its element, never from its name,
   its mod, its editor category or its order in a list.
2. Our parts use the same door. If one needs something the XML cannot say, the XML learns to say it, for everyone.
3. Part data is read from the game's loaded parts, whichever mod brought them. Nobody copies a file into our folder.
4. Few attributes are required, the rest have documented defaults. A number out of range leaves that part without its capability, with
   one log line naming mod, part and attribute. It never stops other parts, the system or the game.
5. Elements, attributes, units, defaults and keys are public once released. They are added to, never renamed, removed or given
   another meaning; a new attribute's default keeps old parts as they were.
6. Our elements start with `PreGame`, so they never clash with one the game adds. When the game has its own, the system's exit page
   says how a part maker moves over.
7. A system with parts is not finished without: a guide for part makers, an asset-only sample mod made from that guide alone, a game
   scenario that uses it, and an architecture test that finds no part ids in the code.

The rovers meet it since 2026-12-16 (Task 9b of [the rover plan](plans/rovers.md)): the guide is
[rovers/making-parts.md](rovers/making-parts.md), the sample `tests/game/mods/pre-game-sample-wheel/` and its scenario `sample-wheel`,
the architecture test in `tests/PreGame.Rovers.Game.Tests/ArchitectureTests.cs`. Open seats (`PreGameSeat`, 2026-12-16) follow
the same line: the sample mod's `Sample_OpenSeat` and `Sample_ClosedSeat` and the `open-seats` scenario. `rovers/game/Content/rover-parts.json` is still
written from the XML (`tools/check-parts.py --write-json`) for the lab and the physics tests, which read no XML yet; the game
never reads it and it does not ship.

When the game gets wheels, motors or suspensions of its own, our `PreGame*` elements go: the rovers system's exit page
([systems/rovers.md](systems/rovers.md)) then gets a section on moving a part over, element by element.
