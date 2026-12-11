# Shared IVA free camera (source)

Unlocks the IVA camera so the player can fly it around the cabin, then hands the seat back. Compiled into each
consumer through `IvaCamera.props`, in the `MeowSci.KsaAbstractions` namespace.

| File | What it does |
| --- | --- |
| `IvaCameraUnlock.cs` | `Apply(harmony, logName)` / `Remove(harmony)`: a delegate to the protected `GameViewport.IvaController` setter and a postfix on `IVASeat.IsCameraInThisSeat` (the seated kitten's head shows while the camera is away). `CanEnable(out reason)`, `Enable()`, `Disable(returnToSeat)`, `Speed` (0.01 to 100 m/s), `Update()` every frame (returns the seat when the vessel, seat or mode goes away), `Reset()`. |
| `UnlockedIvaController.cs` | The `IVAController` subclass that replaces the main viewport's while unlocked: a stock `FlyController` on the same camera, rotation kept in the vessel's body frame, input released while the interface owns it, scroll for speed, `ReturnToSeat`. The viewport stays in IVA mode, so IVA audio and rendering are unchanged. |

Each consumer supplies `private static partial Vehicle? FindVehicle(string vehicleId)` (the vehicle with that id,
or null when none or several have it) as a partial of `IvaCameraUnlock`, from its own vehicle lookup, and calls
`Update()` every frame.

| Consumer | Lookup | Extra |
| --- | --- | --- |
| unscience (`kitchen-sink.lib`, public: unscience's own patcher calls it across assemblies) | `IvaCameraUnlock.Vehicles.cs` (`VehicleProvider`) | `IvaCameraUnlock.Persistence.cs`: the save participant `kitchen-sink-iva-camera`. Checks: `kitchen-sink.tests` (47 IVA camera checks). |
| floaty-mcfloatface | `src/Game/IvaCameraVehicles.cs` | The window's IVA Camera rows, `floaty.camera`, the `cabin` scenario. No save. |

No assembly name is shipped by both mods, so the copies never meet; each keeps its own state. With both installed,
one copy refuses to unlock while the other's `UnlockedIvaController` holds the viewport.

Game seams: `GameViewport.IvaController` (protected setter), `IVASeat.IsCameraInThisSeat(IViewport)`,
`IVAController` (`Seat`, `LastFollowing`, `LastLocalRotation`, `LastFollowingAsmb2Cce`, `LastCursorDiffs`,
`SwitchThisFrame`, input overrides), `FlyController`, `Vehicle.Body2Cce`, `Program.InputViewport`. Check them on a
KSA upgrade.

A change here rebuilds and re-releases both mods (their workflows list `shared/IvaCamera/**`).
