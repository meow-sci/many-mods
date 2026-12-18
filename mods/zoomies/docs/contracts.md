---
type: Contract
title: Zoomies contracts
description: Provider service, shared clock and camera coordination, ready-made design roots, and public part XML.
tags: [contracts, architecture, zoomies]
status: stable
---

# Rules

1. A contract describes what a player or mission can observe or request, and can be answered by a future adapter over KSA.
2. Vehicles use the game's string ID. Calls are main-thread only and return data and service contracts, not KSA internals.
3. Maintain the interfaces, provider and every consumer's documentation together. Internal simulation types stay inside Zoomies.

# StarMap provider

Zoomies exports the single assembly `MeowSci.Zoomies.Contracts` and registers `IZoomiesService` through StarMap's `IModServiceRegistry`
before its dependent mods start. The `Rovers` and `Designs` services are available after Zoomies' AllModsLoaded callback.
A dependent mod declares the required provider and imports the assembly, as pre-game does in `mod.toml`:

```toml
[[StarMap.ModDependencies]]
ModId = "zoomies"
Optional = false
ImportedAssemblies = ["MeowSci.Zoomies.Contracts"]
```

The contract assembly ships once, in Zoomies' payload. The consumer uses a compile-only project reference.
The service aggregate owns the provider's clock and camera layout and supports disposable registration of a consumer's absolute
Vehicles directory. Choose unique design names across registrations. The regular Zoomies design catalogue holds seven rover designs;
with pre-game's registered directory it also offers its three cart designs.

```csharp
namespace MeowSci.Zoomies.Contracts;

public interface IZoomiesService
{
    IRoverService Rovers { get; }
    IRoverDesignService Designs { get; }
    IClockPace Clock { get; }
    CameraLayout Cameras { get; }
    IDisposable RegisterDesignRoot(string directory);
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

The lowest active clock hold wins. `MaximumPace` must be above zero; values smaller than 0.1 are raised to 0.1.
Disposing a hold lets the game return to the chosen pace when no other hold remains. Zoomies installs the clock pacer once.
The rover service reports moving above 0.05 m/s, and events are raised from the main-thread drive frame.
The design service lists missing-part obstacles, replaces the focused editor assembly with native undo available, and opens rover setup.

## Camera window layout

Zoomies provides one game-free `CameraLayout` to coordinate pre-game's preset cameras and rover inspection
cameras. Both systems register their own window instance, preferred local slot, normal size and measured screen bounds after claiming a game
viewport. The layout knows only screen rectangles and window identities. It releases entries when their owning system closes
the window; it never claims a viewport or reads a game type. Each system still independently owns its actual camera leases.
The layout places new windows around the existing bounds and the two HUDs. Reopening a free local slot uses its preferred position
again if there is room. The layout remembers manual changes and schedules a new
placement for both systems when the player asks to arrange or reset. Reset restores normal sizes, while arrange keeps the
current sizes where they fit the viewport work area.

# The part data line

The public content contract of this mod is with people who make parts. KSA is meant to be extended by asset-only mods: XML, meshes and
textures. Once a system's code is installed, new parts for it load the same way and just work ([AGENTS.md](../AGENTS.md)).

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

The rover system has met it since 2026-12-16 (Task 9b of [the rover plan](plans/rovers.md)): the guide is
[rovers/making-parts.md](rovers/making-parts.md), the sample `tests/game/mods/pre-game-sample-wheel/` and its scenario `sample-wheel`,
the architecture test in `tests/Zoomies.Rovers.Game.Tests/ArchitectureTests.cs`. Open seats (`PreGameSeat`, 2026-12-16) follow
the same line: the sample mod's `Sample_OpenSeat` and `Sample_ClosedSeat` and the `open-seats` scenario. `rovers/game/Content/rover-parts.json` is still
written from the XML (`tools/check-parts.py --write-json`) for the lab and the physics tests, which read no XML yet; the game
never reads it at runtime; the Release package ships it in `Content` as diagnostic metadata.

When the game gets wheels, motors or suspensions of its own, our `PreGame*` elements go: the rovers system's exit page
([systems/rovers.md](systems/rovers.md)) then gets a section on moving a part over, element by element.
