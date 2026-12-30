---
type: Guide
description: How Conductor ties engine commands, light switches, stage gates and HUD geometry together.
---

# Controls

Build with `dotnet build mods/conductor/Conductor.slnx -c Release`. Run `dotnet run -c Release --no-build --project mods/conductor/tests/Conductor.Tests.csproj` to check the stage boundaries and the command math.

The StarMap entry owns input patches, the Mods entry, and the wheel and both panels. The top sector opens Engines and the right sector opens Lights. The bottom sector toggles all lights and the left sector toggles all landing legs. A six-dot handle at the upper left marks the draggable header. A mostly horizontal drag on the lower-right grip on either panel changes the width from 37 to 33 font units by shortening the slider tracks. Dragging past either width bound scales the entire panel. Vertical drags project movement onto the starting diagonal. Right-click resets width and scale. The layout stores the width reduction in font units, the clamped scale and the fraction of free space at the left and top in `conductor/settings.json` for Engines and `conductor/lights.json` for Lights under the KSA instance directory. Writes happen on release or reset.

Conductor imports the same [RadialMenu](../../../shared/RadialMenu/README.md) sources as Dance Party. The library handles placement, scaling, drawing, hit testing and dismissal. Conductor sets the wheel scale to 0.75 and the independent text scale to 1.0 and supplies the icons, captions, actions and optional indicator colors. Only the open wheel reads switch and landing leg state for its dots. All lights uses the panel’s mixed-state rule and calls `LightControls.SetAll`. Legs sets the native `TimeGoal` on each `LandingLegAnimation` to zero or its own duration. Mixed legs deploy together. The dot follows the target, so a second click reverses a moving leg. KSA runs the animation. KSA skips the viewport draw callback with the HUD hidden. A postfix on the DrawUI setter dismisses the wheel immediately so it cannot intercept clicks. Open panels resume when the HUD returns.

The direct `Program.OnDrawUiViewports` postfix avoids reflected callback arguments and exits before game access when no UI is open. Profiling is opt-in through the harness. The scroll child uses one spacer and one ImGui ID scope per visible, editable module. Unstaged rows only draw and test their rectangle for a tooltip. ImString values are frame-local. Opening a panel, first use of a limit or light template, growing geometry buffers, settings I/O and harness JSON can allocate outside steady-state drawing.

An engine is available if its positive sequence has fired or Conductor has seen the controller active. The stock Rocket loads with seven active engines in sequence one while the vehicle is at zero. Remember that early activation on the live controller in the weak settings table so turning it off still allows turning it back on. This flag does not count as a cap or enable the solver pass. Recheck stage, membership and full control before queuing an activation or changing the percentage.

# Lights

The Lights viewport shows up to eight switch groups, fewer when space is tight. The list scrolls independently of the master and diagram. The master, reset and diagram still include offscreen groups. Read the same LightModule list that PartTree uses for rendering. Each distinct PowerConsumer from Parent.FullPart.LightSwitch owns one row. Ignore stale switches on detached trees. A module with DisableInIva bypasses the switch in KSA, so it and lights with no circuit each get their own row. Rebuild the cached membership lists when module order, identities or switches change. Dismiss stale pickers. Lights have no staging gate.

The ALL button turns every light off when any are on, otherwise it turns all lights on. It synchronizes Vehicle.LightsOn through ToggleLights and sets all represented switches even when previously mixed. A row writes LightIsActive on its own circuit. Switchless emitters are muted by setting their local intensity to zero. The slider retains its value while off. Left through center spans 0–100% and center through right spans 100–500%. Each member scales its own original intensity.

A weak table stores the brightness ceiling for each live vehicle. The master starts at 100% and can be raised to 500%. Right-clicking the master restores 100% while preserving the individual settings. Linked lights follow the master across its full range. An explicit cap, including 100%, applies the lesser of the saved percentage and the master. Only a row brightness edit sets a cap. Color edits and switch changes preserve the link. Right-clicking a row relinks it, and Reset also restores its original colors. Reset all relinks every row and restores the 100% master. Reapply the ceiling on input and when the open panel sees changed membership. There is no idle scan or additional light hook.

Part definitions share LightModule.TemplateData. On first edit, give that module a private template with its own FloatReference and ColorRgbReference, preserving transform, cone, range and rendering flags. Color edits update both the RGB fields and the resolved Value. Reset reads each original independently. KSA reads the result in LightModule.UpdateRenderData with no Conductor patch or background update.

# Vehicle throttle

The vertical line control uses the same draw-list approach as the Rovers limit sliders. The master reads Vehicle.GetManualThrottle and writes only ManualControlInputs.EngineThrottle via a typed field accessor during user input. Clamp the request to the range from GetMinThrottle to 100%. KSA alone handles G-load restrictions. Check full authority, native time warp lockout and manual burn mode. During automatic burns show PlannedBurnThrottle read-only. Neither path changes ignition.

Keep a fixed 0–100% scale on each row. Shading marks the portion above the master. The gold handle shows the lower of master and saved cap, and the tooltip shows the saved setting. A new positive cap respects the engine minimum up to the current master. Zero commands a cut. Reset and right-click return to linked mode. Reset all runs through the same stage and authority checks. No master change writes to the per-engine settings.

# Solver

A Harmony postfix runs after the flight computer fills the engine commands. It returns immediately if the game commanded no burn or the non-default limit count is zero. Otherwise it caps each positive command at the stored absolute fraction and cancels burn duration at zero so the rocket’s minimum clamp cannot restart it. The worker reads each limit from a volatile float on a weakly keyed setting. A negative value means linked. A 100% override remains explicit in the UI but needs no extra solver work. Identity follows the controller across stage splits. A PartTree disposal hook removes only limits on engines that still belong to the discarded tree. KSA owns the activation input queue and serialization.

# Geometry

Assembly +X is forward. Project vehicle-space part boxes on Z/X, then draw engine centers or light origins on Z/Y looking along the stack. Fit the aft view separately. Cache the local rectangles and markers until size, part count, engine count or the PartTree.States identity changes. KSA replaces States when rebuilding the part tree. Use the light transform position and its parent’s assembly matrix, including subparts. Draw every marker in the hovered group last in both projections. Sort on-screen arrow tips vertically and fan the lines apart for lights close together. Project the hovered part center with the vehicle’s assembly-to-ego matrix and current main camera every frame, then scale into the ImGui viewport. Reject targets behind the camera or outside the view.
