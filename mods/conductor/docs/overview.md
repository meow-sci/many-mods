---
type: Guide
description: How Conductor ties engine commands, stage gates and HUD geometry together.
---

# Controls

Build with `dotnet build mods/conductor/Conductor.slnx -c Release`. Run `dotnet run -c Release --no-build --project mods/conductor/tests/Conductor.Tests.csproj` to check the stage boundaries and the command math.

The StarMap entry owns input patches, the Mods entry, and the wheel and panel. Both activation paths open the same cursor-anchored sector. A six-dot handle at the upper left marks the draggable header. Dragging the lower-right grip projects the pointer delta onto the original window diagonal. Right-click resets scale. The layout stores the clamped scale and the fraction of free space at the left and top in `conductor/settings.json` under the KSA instance directory. Writes happen on release or reset.

The direct `Program.OnDrawUiViewports` postfix avoids reflected callback arguments and exits before game access when no UI is open. Profiling is opt-in through the harness. Wheel geometry is precomputed. The scroll child uses one spacer and one ImGui ID scope per visible, editable module. Unstaged rows only draw and test their rectangle for a tooltip. ImString values are frame-local. Opening a panel, first use of a limit, growing geometry buffers, settings I/O and harness JSON can allocate outside steady-state drawing.

The library reads the engine’s positive sequence against the vehicle’s active sequence. The stock Rocket starts with seven active switches at sequence one while the vehicle is at zero. A staged switch can also be off. Recheck stage, membership and full control before queuing an activation or changing the percentage.

# Vehicle throttle

The vertical line control uses the same draw-list approach as the Rovers limit sliders. The master reads Vehicle.GetManualThrottle and writes only ManualControlInputs.EngineThrottle via a typed field accessor during user input. Clamp the request to the range from GetMinThrottle to 100%. KSA alone handles G-load restrictions. Check full authority, native time warp lockout and manual burn mode. During automatic burns show PlannedBurnThrottle read-only. Neither path changes ignition.

Keep a fixed 0–100% scale on each row. Shading marks the portion above the master. The gold handle shows the lower of master and saved cap, and the tooltip shows the saved setting. A new positive cap respects the engine minimum up to the current master. Zero commands a cut. Reset and right-click return to linked mode. Reset all runs through the same stage and authority checks. No master change writes to the per-engine settings.

# Solver

A Harmony postfix runs after the flight computer fills the engine commands. It returns immediately if the game commanded no burn or the non-default limit count is zero. Otherwise it caps each positive command at the stored absolute fraction and cancels burn duration at zero so the rocket’s minimum clamp cannot restart it. The worker reads each limit from a volatile float on a weakly keyed setting. A negative value means linked. A 100% override remains explicit in the UI but needs no extra solver work. Identity follows the controller across stage splits. A PartTree disposal hook removes only limits on engines that still belong to the discarded tree. KSA owns the activation input queue and serialization.

# Geometry

Assembly +X is forward. Project vehicle-space part boxes on Z/X, then draw the engine centers on Z/Y looking along the stack. Fit the aft view separately. Cache the local rectangles and markers until size, part count, engine count or the PartTree.States identity changes. KSA replaces States when rebuilding the part tree. The hovered marker draws last in both projections. Project the hovered part center with the vehicle’s assembly-to-ego matrix and current main camera every frame, then scale into the ImGui viewport. Reject targets behind the camera or outside the view.
