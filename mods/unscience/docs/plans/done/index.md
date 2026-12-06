# Completed plans

Implemented, superseded or abandoned plans from the pre-monorepo history. Code may have moved since; check the current READMEs.

* [Blinky API Gaps — Implementation Plan](API_BLINKY_GAPS_PLAN.md) - This plan closes the gap between blinky.lib's full feature set and what unladen-swallow currently exposes over HTTP RPC.
* [Garry's Torch HTTP RPC API — Implementation Plan](API_GARRYS_TORCH_PLAN.md) - Add HTTP RPC endpoints for the Garry's Torch vehicle welding system to the unladen-swallow server.
* [BLINKY IDEA](BLINKY_IDEA.md) - the existing "blinken" mod loads a vehicle with engine parts with name/ids in a specific format to act as x/y coordinate reference for that engines location in a LCD grid in ksa
* [Blinky Mod — Implementation Plan](BLINKY_PLAN.md) - Blinken operates on pre-existing vehicles where engine parts are named with the convention `pixel{row}{col}_{a|b}`:
* [overview](BLINKY_UPGRADES_IDEA.md) - blinky is now working well as designed.
* [BLINKY UPGRADES PLAN](BLINKY_UPGRADES_PLAN.md) - Plan notes: BLINKY UPGRADES PLAN.
* [CANNER IDEA](CANNER_IDEA.md) - i want to be able to make 3d shapes and animations.
* [CANNER — Multi-Grid Blinky Refactor Plan](CANNER_PLAN.md) - Refactor blinky to support multiple named grids per vehicle.
* [con-man](CON_MAN_IDEA.md) - Plan notes: con-man.
* [DOH Mod — Dynamically Originating Hominids](DOH_MOD_PLAN.md) - We need a new mod called "doh" (Dynamically Originating Hominids) that allows programmatic spawning of kittens in the KSA game with per-kitten material customization.
* [Fix IVA Parts Rendering](FIX_IVA_PARTS_PLAN.md) - After a recent KSA game update, interior (IVA) parts no longer render unless the camera is in IVA mode.
* [FLEXO IDEA](FLEXO_IDEA.md) - Plan notes: FLEXO IDEA.
* [Flexo — Robotics Mod for KSA](FLEXO_PLAN.md) - KSA's Part/SubPart system is entirely static — Parts in a vehicle maintain fixed transforms relative to their parent.
* [GRANT MOD IDEA](GRANT_MOD_IDEA.md) - Ok. It's time to unify things inside the "unscience" mod
* [Unscience Supermod — Unification Plan](GRANT_MOD_PLAN.md) - Unify 11 standalone mods into a single unscience supermod that presents one top-level ImGui window.
* [MAJOR](GRANT_NEXT_CHANGES.md) - using "mod-a"/"mod-a.lib" as an example mod name for illustrative purposes which represents all mods and their libs
* [GRANT REFACTOR IDEA](GRANT_REFACTOR_IDEA.md) - this repository is a set of mods for a game ksa.
* [Unscience Refactor Plan](GRANT_REFACTOR_PLAN.md) - This document defines a sequenced set of refactoring tasks to restructure the `ksa-mod-experiments` repository.
* [How Space-Tape Grid Lines Work](HOW_SPACE_TAPE_GRID_LINES_WORK.md) - The grid lines are rendered via KSA's `GizmosRenderer` — a dedicated debug/gizmo rendering system built on Vulkan that accumulates line (and sphere) draw calls each frame and then flushes them to the GPU in a single...
* [HUMBLE ARTEEST IDEA](HUMBLE_ARTEEST_IDEA.md) - I want to investigate how to implement a mod in KSA that allows for "painting" parts.
* [Humble Arteest — Part Painting Deep Dive Analysis & Implementation Plan](HUMBLE_ARTEEST_PLAN.md) - Can we "paint" vehicle parts at runtime in KSA?
* [problems with existing](KEYFRAME_CHANGES.md) - this means that when pushing an animation into the keyframe list it should only encapsulate that animation itself
* [Overview](KIWIS_MARBLES_IDEA.md) - The mod will be named "kiwis-marbles" and the "kiwis-marbles" and "kiwis-marbles.lib" csharp projects are already created and added to the solution
* [Kiwi's Marbles — Implementation Plan](KIWIS_MARBLES_PLAN.md) - A mod for repositioning celestial bodies (planets, moons) in-game by "welding" them to follow other celestial bodies or vehicles at user-defined offsets.
* [Load SubParts Follow Alert Analysis](LOAD_SUBPARTS_LOGS_ANALYSIS.md) - When Space Tape generates SubPart thumbnails from the `Load SubParts` modal, KSA repeatedly displays cyan timed alerts such as `Following Rocket`.
* [MARQUE IDEA](MARQUE_IDEA.md) - use ksa and imgui skills to implement a new feature in the marque mod
* [SubmodUI Conformance & UI Redesign Plan](MOAR_UI_REFACTOR_PLAN.md) - `SubmodUI` is a static helper class defined in `ksa-abstractions.lib/SubmodUI.cs`.
* [Glass Mod — Implementation Plan](MOD_GLASS_PLAN.md) - Camera FOV override mod that simulates looking through different camera lenses (telephoto, standard, wide-angle, etc.) by changing the game camera's field of view at runtime.
* [overview](NEW_ANIMATIONS.md) - to add new animations that can be supported in the keyframe animation system.
* [overview](NEW_ANIMATIONS2.md) - to add new animations that can be supported in the keyframe animation system.
* [Camera Controller Override — Next Changes Plan](NEXT_CAMERA_CHANGES_PLAN.md) - Plan notes: Camera Controller Override — Next Changes Plan.
* [PARTS NOW — Runtime Part / SubPart Loading for KSA](PARTS_NOW_PLAN.md) - Everything below this section is the plan as written before implementation.
* [active harmony patch consolidation](POST_GRANT_TASKS.md) - Plan notes: active harmony patch consolidation.
* [refactors](REFACTORS.md) - perform a /git-commit after each task is complete
* [mods remaining for refactor](REFACTOR_REMAINING_MODS_PLAN.md) - these mods have not yet been refactored to
* [RPC Camera Animation Endpoint — Implementation Plan](RPC_CAMERA_PLAN.md) - Expose the `camera-controller-override` animation system over the `unladen-swallow.lib` RPC server.
* [SKITTLES IDEA](SKITTLES_IDEA.md) - this is an idea for a ksa game mod.
* [Skittles — Global ImGui Theme Manager](SKITTLES_PLAN.md) - Skittles is a KSA game mod that provides global ImGui theming across the entire application.
* [SPACE TAPE CAMERA CONTROLS IDEA](SPACE_TAPE_CAMERA_CONTROLS_IDEA.md) - Plan notes: SPACE TAPE CAMERA CONTROLS IDEA.
* [Space Tape Camera Controls — Implementation Plan](SPACE_TAPE_CAMERA_CONTROLS_PLAN.md) - Add camera snap-to-view functionality and an optional grid plane overlay to the Space Tape part editor.
* [idea overview](SPACE_TAPE_COMBINE_IDEA.md) - the inanimate-carbon-rod ksa mod was created first which can render SubPart thumbnails, show them in an ImGui scrollable pane and has a ImGui popup window to render high-res version with a rotation animation.
* [Space Tape Combine Plan](SPACE_TAPE_COMBINE_PLAN.md) - Combine the `inanimate-carbon-rod` (ICR) mod into `space-tape`, and refactor the Space Tape UI so the Unscience submod panel is minimal, SubPart browsing lives in a dedicated floating window tied to the Part Editor,...
* [Space-Tape Part Editor — Fix SubPart Click Detection](SPACE_TAPE_FIX_CLICKS_PLAN.md) - The custom part editor cannot detect mouse hover or clicks on rendered SubPart meshes.
* [Space Tape: Fix Tank XML Elements — Implementation Plan](SPACE_TAPE_FIX_XML_ELEMENTS_PLAN.md) - The tank XML serialization in space-tape produces XML that KSA cannot parse correctly.
* [SPACE TAPE FLEET GAPS1](SPACE_TAPE_FLEET_GAPS1.md) - Plan notes: SPACE TAPE FLEET GAPS1.
* [Space-Tape Fleet Gaps #1 — Interaction & UX Plan](SPACE_TAPE_FLEET_GAPS1_PLAN.md) - The space-tape Part editor has five interaction gaps compared to the game's built-in vehicle editor:
* [SPACE TAPE FROM PARTS TANKS IDEA](SPACE_TAPE_FROM_PARTS_TANKS_IDEA.md) - Plan notes: SPACE TAPE FROM PARTS TANKS IDEA.
* [Space Tape: Import From Parts, Tanks, & Connectors — Implementation Plan](SPACE_TAPE_FROM_PARTS_TANKS_PLAN.md) - Expand space-tape's part editor so it can:
* [Space Tape Grid Line Improvements Plan](SPACE_TAPE_GRID_LINE_IMPROVEMENTS_PLAN.md) - Make Space Tape's grid color and opacity controls behave predictably using code-only mod changes.
* [SPACE TAPE IDEA](SPACE_TAPE_IDEA.md) - Use a fleet of 6 for this
* [SPACE TAPE IDEAS](SPACE_TAPE_IDEAS.md) - Plan notes: SPACE TAPE IDEAS.
* [SPACE TAPE NEXT STEPS 1](SPACE_TAPE_NEXT_STEPS_1.md) - Plan notes: SPACE TAPE NEXT STEPS 1.
* [SPACE TAPE NEXT STEPS 10](SPACE_TAPE_NEXT_STEPS_10.md) - Plan notes: SPACE TAPE NEXT STEPS 10.
* [SPACE TAPE NEXT STEPS 11](SPACE_TAPE_NEXT_STEPS_11.md) - Plan notes: SPACE TAPE NEXT STEPS 11.
* [SPACE TAPE NEXT STEPS 12](SPACE_TAPE_NEXT_STEPS_12.md) - Plan notes: SPACE TAPE NEXT STEPS 12.
* [SPACE TAPE NEXT STEPS 13](SPACE_TAPE_NEXT_STEPS_13.md) - Plan notes: SPACE TAPE NEXT STEPS 13.
* [SPACE TAPE NEXT STEPS 14](SPACE_TAPE_NEXT_STEPS_14.md) - Plan notes: SPACE TAPE NEXT STEPS 14.
* [SPACE TAPE NEXT STEPS 2](SPACE_TAPE_NEXT_STEPS_2.md) - Plan notes: SPACE TAPE NEXT STEPS 2.
* [SPACE TAPE NEXT STEPS 3](SPACE_TAPE_NEXT_STEPS_3.md) - Plan notes: SPACE TAPE NEXT STEPS 3.
* [SPACE TAPE NEXT STEPS 4](SPACE_TAPE_NEXT_STEPS_4.md) - Plan notes: SPACE TAPE NEXT STEPS 4.
* [SPACE TAPE NEXT STEPS 5](SPACE_TAPE_NEXT_STEPS_5.md) - Plan notes: SPACE TAPE NEXT STEPS 5.
* [SPACE TAPE NEXT STEPS 6](SPACE_TAPE_NEXT_STEPS_6.md) - Plan notes: SPACE TAPE NEXT STEPS 6.
* [SPACE TAPE NEXT STEPS 7](SPACE_TAPE_NEXT_STEPS_7.md) - Plan notes: SPACE TAPE NEXT STEPS 7.
* [SPACE TAPE NEXT STEPS 8](SPACE_TAPE_NEXT_STEPS_8.md) - Plan notes: SPACE TAPE NEXT STEPS 8.
* [SPACE TAPE NEXT STEPS 9](SPACE_TAPE_NEXT_STEPS_9.md) - Plan notes: SPACE TAPE NEXT STEPS 9.
* [Space Tape — In-Game Part Editor](SPACE_TAPE_PLAN.md) - Space Tape is a Part editor mod for KSA that lets players compose new Parts from existing SubParts.
* [Simple Movement Feature Specification](SPEC.md) - Implement a simple camera animation that moves the camera away from its current target over 5 seconds using Harmony runtime patching of the Controller.OnFrame method.
* [STEELY IDEA](STEELY_IDEA.md) - I want a KSA game mod which is a mission mod.
* [Steely-Eyed Missile Kitten — Implementation Plan](STEELY_PLAN.md) - Create both project directories, `.csproj` files, `mod.toml`, `Patcher.cs`, and a minimal `Mod.cs` that compiles and loads into KSA.
* [Subparts Go Brrrr — VRAM Optimization Plan](SUBPARTS_GO_BRRRR_PLAN.md) - The `inanimate-carbon-rod` mod generates Vulkan thumbnail images for every subpart's `PartTemplate`.
* [Subpart Thumbnails — Runtime Generation Plan](SUBPART_THUMBS_IDEA.md) - The KSA vehicle editor displays 128×128 icon thumbnails for every selectable part.
* [Inanimate Carbon Rod — Subpart Thumbnail Generator: Implementation Plan](SUBPART_THUMBS_PLAN.md) - `inanimate-carbon-rod` is a KSA mod + unscience supermod submod that generates runtime GPU thumbnails for subpart `PartTemplate` objects (those with `IsSubPart == true`) which the game skips by default.
* [SUBPART VRAM OPTIMIZATION ANALYSIS](SUBPART_VRAM_OPTIMIZATION_ANALYSIS.md) - Deep Dive: VRAM Control for Inanimate Carbon Rod Thumbnails The Core Problem Every thumbnail your mod generates is a Vulkan image allocated in device-local VRAM via ThumbnailReference.CreateImageView().
* [Keyframe Animation System - Timing Analysis & Fix Plan](TIMING_ANALYSIS_AND_FIX.md) - After deep analysis of the animation system, I've identified three critical bugs that cause timing inconsistencies and incomplete animations:
* [kiwis-marbles](UI_DESIGN_TWEAKS.md) - Plan notes: kiwis-marbles.
* [overview](UI_REFACTOR_BLINKY.md) - Replace the current create section layout with a 4-column table:
* [Unladen Swallow RPC Feature Plan](UNLADEN_SWALLOW_FEATURES.md) - Before adding any new vehicle-targeted endpoints, extract a shared helper into `unladen-swallow.lib` that all endpoints use.
* [overview](UNLADEN_SWALLOW_IDEA.md) - unladen-swallow mod name comes from monty python and the holy grail, its a joke about birds carrying coconuts.
* [Unladen Swallow — Implementation Plan](UNLADEN_SWALLOW_PLAN.md) - This plan implements the `unladen-swallow` mod: an HTTP RPC server embedded in a KSA mod that exposes other mods' functionality over HTTP.
* [ZIPPO ANIMATIONS IDEA](ZIPPO_ANIMATIONS_IDEA.md) - the zippo mod currently allows for a UI which can turn light parts on/off and change their color
* [Zippo Light Animations — Implementation Plan](ZIPPO_ANIMATIONS_PLAN.md) - Add a queue-based light animation system to the existing zippo mod.
