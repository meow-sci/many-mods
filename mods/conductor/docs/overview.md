---
type: Guide
description: How Conductor ties engine commands, stage gates and HUD geometry together.
---

# Controls

Build with `dotnet build mods/conductor/Conductor.slnx -c Release`. Run `dotnet run -c Release --no-build --project mods/conductor/tests/Conductor.Tests.csproj` to check the stage boundaries and the command math.

The StarMap entry owns input patches, the Mods entry, and the wheel and panel. Both activation paths open the same cursor-anchored sector. Only the header moves the panel. The scroll child uses one ImGui ID scope per module. Unstaged rows only draw and test their rectangle for a tooltip.

The library reads the engine’s positive sequence against the vehicle’s active sequence. The stock Rocket starts with seven active switches at sequence one while the vehicle is at zero. A staged switch can also be off. Recheck stage, membership and full control before queuing an activation or changing the percentage.

# Solver

A Harmony postfix runs after the flight computer fills the engine commands. It scales each positive command once and cancels burn duration at zero so the rocket’s minimum clamp cannot restart it. The simulation worker only reads a volatile integer on a weakly keyed setting. Identity follows the controller across stage splits. A reload creates fresh controllers. KSA owns the activation input queue and serialization.

# Geometry

Assembly +X is forward. Project vehicle-space part boxes on Z/X, then draw the engine centers on Z/Y looking along the stack. Fit the aft view separately. The hovered marker draws last in both projections. Project the same part center with the vehicle’s assembly-to-ego matrix and current main camera every frame, then scale into the ImGui viewport. Reject targets behind the camera or outside the view.
