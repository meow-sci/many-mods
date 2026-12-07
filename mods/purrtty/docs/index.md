---
okf_version: "0.2"
---

purrTTY is the in-game terminal emulator mod (libghostty-vt engine, TerminalKit text renderer, ImGui windows and in-world panels); repository-wide docs (build layer, distribution, releases, CI, commits) are in [../../../docs/](../../../docs/index.md).

# purrTTY knowledge bundle

Start with [purrTTY overview](overview.md); the mod's working rules are in [../AGENTS.md](../AGENTS.md).

## Orientation

* [purrTTY overview](overview.md) - What purrTTY does, how its projects fit together, what it ships, and how to build, test and run it from the repository root.
* [Build and test](build-and-test.md) - purrTTY-specific build facts, the current KSA compatibility baseline, the three-OS CI test matrix, test-writing rules and where the native libghostty-vt and fontstack libraries come from.
* [Testing purrTTY in the game](game-tests.md) - The harness bridge commands (open a terminal, type, read the screen, kitty images, renderer and memory figures, profiler rows) and the terminal, htop, world, profiler, kitty and pty scenarios.
* [Code navigation](code-navigation.md) - File-by-file map of the binding, backend, frontend, text renderer (TerminalKit), PTY layer, game mod, custom shells, in-world subsystem and layouts.
* [How-to recipes](how-to.md) - Recipes for changing rendering, adding themes, extending the binding, adding shells, in-world terminals, terminals on the Flat Terminal part, theming, layouts, startup commands and deploying.

## Design

* [purrTTY architecture](architecture.md) - The three-layer design (ImGui frontend drawing with TerminalKit, renderer-neutral backend, vendored libghostty-vt binding), project dependencies, named terminals, in-world terminals and layouts.
* [Text renderer (TerminalKit grid, FreeType + HarfBuzz)](text-renderer.md) - How purrTTY draws terminal text and kitty images with TerminalKit: layers, per-frame data flow for windows and in-world panels, font resolution order, sprite glyphs and their alpha model, atlases and their growth, kitty image textures (uploads, budget, eviction), DPI, zero-allocation rules, threading and GPU memory.
* [Profiling purrTTY in the game](profiling.md) - purrTTY's main-thread and GPU rows in KSA's own profiler (View > Profiler): which hook each measures, where it sits, its cost when closed, and reading it in a harness run.
* [kFS extension (exploration branch)](kfs/index.md) - The kFS knowledge bundle (kC, kASM, kVM, host layer, extension points) behind purrTTY's experimental kFS extension: light/actuator/animation-part services, in-game PTYs for programs, purr console verbs, the Neovim editor and the kC/kASM language server. Plans and spikes are in plans/kfs/. Only on explore/purrtty-kfs.
* [Key behaviors and gotchas](gotchas.md) - Numbered key behaviors and pitfalls: threading, dirty flags, ConPTY pump, input encoding, kitty graphics, in-world teardown, transparency, frame tick and HDR brightness, layout persistence, the TerminalKit text renderer, in-game PTYs.

## Compatibility

* [KSA 5949 compatibility review](ksa-5949-compatibility.md) - Per-touchpoint review of purrTTY against KSA 2026.11.25.5949, including the close-on-exec pty fix for KSA self-restarts.
* [KSA 5901 compatibility review](ksa-5901-compatibility.md) - Per-touchpoint review of purrTTY against KSA 2026.11.16.5901, including the off-screen ImGui dynamic-rendering change.
* [KSA 5801 compatibility review](ksa-5801-compatibility.md) - Per-touchpoint review of purrTTY against KSA 5801 and the offline Harmony patch-probe methodology.

## Research

* [BRUTAL ImGui notes](BRUTAL_IMGUI_NOTES.md) - Notes on font loading (the .iamttf trick), font push/pop and other BRUTAL ImGui usage in KSA.
* [KSA ImGui links and snippets](KSA_IMGUI_NOTES_LINKS.md) - Community links and small code snippets for ImGui DPI scaling and textures in KSA.
* [KSA camera system analysis](KSA_CAMERA_CODE_ANALYSIS.md) - Reference for driving the KSA game camera from a mod: types, instance access and code examples, written against an older KSA build.
* [Capturing terminal output](TERM_CAPTURE_NOTES.md) - Commands for recording and inspecting a program's raw escape-sequence output (script, xxd, asciinema).
* [Windows console references](WINDOWS_TERMINAL_NOTES.md) - Links to Microsoft docs on console virtual-terminal sequences and ConPTY sessions.

## Plans (open)

* [Terminal audio plan](plans/AUDIO_PLAN.md) - Plan to route terminal audio from the escape stream through the OSC sidecar to KSA's FMOD sound system.
* [Sixel graphics plan](plans/SIXEL_PLAN.md) - Plan to decode sixel DCS streams and render them through the existing kitty-graphics image path.
* [Kitty graphics plan](plans/KITTY_PLAN.md) - Kitty graphics protocol support: phases 0-1 (spike, MVP) are done; Unicode virtual placeholders and polish remain.
* [Frame reader caveats](plans/GHOSTTY_REFACTOR_TODOs.md) - Known limitation: the render frame reader omits hyperlink, semantic-prompt, protected and kitty data per cell.
* [purrOS idea](plans/OS_IDEA.md) - Goals for a real minimal operating system, using a distro package manager, as an in-game use of the terminal.
* [purrOS analysis](plans/OS_ANALYSIS.md) - Research and architecture decision for a minimal OS as a standalone KSA mod with purrTTY as its terminal UI.
* [purrOS implementation plan](plans/OS_PLAN.md) - Fine-grained, agent-sized task plan for building purrOS.

## Historical (done, retired or superseded)

* [Direct-Vulkan renderer feasibility](plans/LIBGHOSTTY_VULKAN_FEASIBILITY.md) - Feasibility analysis of rendering the terminal grid with an instanced Vulkan glyph pipeline instead of ImGui draw lists; superseded by the TerminalKit renderer (text-renderer.md).
* [Direct-Vulkan renderer plan](plans/LIBGHOSTTY_VULKAN_PLAN.md) - Phased plan for a hybrid offscreen Vulkan glyph grid presented inside the ImGui window; superseded by the TerminalKit renderer, which draws in an ImGui draw-list callback instead (text-renderer.md).
* [Feature tracking (pre-libghostty)](FEATURE_TRACKING.md) - Feature status of the retired bespoke VT emulator compared with the TypeScript reference; superseded by the libghostty-vt migration.
* [RPC terminal sequences](RPC_TERM_SEQUENCES.md) - Custom CSI and OSC 1010 sequences of the retired escape-sequence RPC that drove game actions from a shell.
* [libghostty-vt migration plan](plans/LIBGHOSTTY_ANALYSIS.md) - Plan, now implemented, to replace the bespoke VT emulator with vendored libghostty-vt.
* [Code review 2026-06-10](plans/CODE_REVIEW_2026-06-10.md) - Wide-scale code review whose findings A1-A6 were all fixed on 2026-06-11.
* [In-world quad plan](plans/GAME_SPACE_QUAD_PLAN.md) - Original plan to render the terminal onto a 3D in-world quad; implemented and since extended to N in-world terminals.
* [Terminal management refactor plan](plans/TERMINAL_MANAGEMENT_REFACTOR_PLAN.md) - Completed plan for named terminals, per-target theming and N in-world instances.
* [Terminal layout manager plan](plans/TERM_MANAGER_PLAN.md) - Implemented plan for saved layouts of 2D and in-world terminals, with as-built deviations noted.
* [In-world quad opacity plan](plans/TERM_QUAD_OPACITY.md) - Implemented plan for faithful per-pixel transparency of in-world terminal quads.
* [Restore UI features after libghostty](plans/GHOSTTY_FEATURES.md) - Request to rebuild tabs, themes, fonts and opacity settings after the libghostty switch; delivered by the theme dialog and named terminals.
* [Custom shell line-editing features](plans/bugs/BUG_CUSTOM_SHELLS_BASE_FEATURES.md) - Missing line-editing shortcuts in the base custom shell (Ctrl+C, word delete, cursor movement); now implemented in BaseLineBufferedShell.
* [Camera basics UI improvements](plans/investigations/CAMERA_BASICS_IMPROVEMENT_PLAN.md) - Small UI fixes for the retired camera-basics test panel.
* [Camera basics integration test plan](plans/investigations/CAMERA_BASICS_INTEGRATION.md) - Integration test plan for the retired camera-basics experiment.
* [Camera basics manual testing checklist](plans/investigations/CAMERA_BASICS_TESTING.md) - Manual in-game checklist for the retired camera-basics experiment.
* [Camera behavior investigation](plans/investigations/CAMERA_BEHAVIOR.md) - Investigation of KSA camera follow/orbit behavior for the retired camera RPC work.
* [KSA camera observations](plans/investigations/KSA_CAMERA_OBSERVATIONS.md) - In-game observations of KSA camera functions such as Program.GetCamera and Universe.MoveCameraTo.
* [Moved window does not repaint](plans/done/AFTER_IMGUI_DRAWLIST_OPTIMIZATIONS_MOVING_WINDOW_DOESNT_REPAINT.md) - Fixed bug: draw-list caching left content in place when the window moved.
* [Settings shell menu placeholders](plans/done/BUG_SETTINGS_SHELL_INCORRECT_OPTIONS.md) - Fixed bug: placeholder custom-shell entries in Settings > Shells replaced by Game Console.
* [Camera RPC actions](plans/done/CAMERA_RPC_ACTIONS.md) - Done plan for camera RPC actions in the retired Skunkworks test mod.
* [Separate escape-sequence RPC project](plans/done/CLEAN_SEPARATION_OF_TERM_ESCAPE_RPC.md) - Done plan to move escape-sequence RPC handlers into their own project (the RPC has since been retired).
* [Game shell clear vs Ctrl+L](plans/done/CUSTOM_GAME_SHELL_FEATURE_CLEAR_HISTORY.md) - Done: Ctrl+L clears the screen, clear also wipes scrollback.
* [Custom shell contract refactor](plans/done/CUSTOM_GAME_SHELL_REFACTOR.md) - Done plan that split the custom shell contract and implementations into their own projects.
* [Vehicle action escape sequences](plans/done/CUSTOM_TERM_SEQUENCE_PLAN.md) - Done plan listing vehicle and flight-computer enums exposed through the retired escape-sequence RPC.
* [Game shell shows no output](plans/done/GAME_SHELL_BUG_NO_OUTPUT.md) - Fixed bug: Game Console shell output was received but not displayed.
* [Game Console shell](plans/done/GAME_SHELL_CONSOLE.md) - Done plan for the Game Console custom shell that runs commands through the game console.
* [GameStuffShell plan](plans/done/GAME_STUFF_SHELL.md) - Done plan for a bash-like custom shell with streams and pipes; no longer in the tree.
* [Hide tab bar with one session](plans/done/HIDE_TAB_BAR_ONLY_ONE.md) - Done: hide the tab bar when only one session is open.
* [ImGui draw-list caching plan](plans/done/IMGUI_DRAWLIST_PLAN.md) - Done plan for reusing per-cell ImGui draw commands of the pre-libghostty renderer.
* [ImGui render-loop optimization analysis](plans/done/IMGUI_IMPROVEMENTS_opus4.5.md) - Analysis of the pre-libghostty ImGui render loop with optimization proposals.
* [ImGui timing results](plans/done/IMGUI_TIMING_RESULTS.md) - Measured render-loop timings before and after the ImGui optimizations.
* [ImGui work reduction plan](plans/done/IMGUI_WORK_REDUCTION.md) - Done plan to skip unnecessary work in the pre-libghostty render hot path.
* [Shell selection for new sessions](plans/done/NEW_SESSIONS_ALLOWS_SHELL_SELECTION.md) - Done: new sessions let the user pick a shell.
* [Real std streams for custom shells](plans/done/REAL_STD_STREAMS.md) - Done plan for separate stdout/stderr streams in custom shells.
* [Session selection does not focus](plans/done/SESSION_SELECTION_DOES_NOT_FOCUS.md) - Empty record of a fixed focus bug when selecting a session.
* [Shell switching guide](plans/done/SHELL_SWITCHING_GUIDE.md) - Guide to switching shells in the pre-libghostty purrTTY.
* [Socket RPC plan](plans/done/SOCKET_RPC_PLAN.md) - Done plan for a Unix-socket RPC server; the RPC has since been retired.
* [ImGui timing instrumentation plan](plans/done/TIME_IMGUI_PLAN.md) - Done plan for stopwatch instrumentation of the ImGui render loop.
* [Tracing performance improvement](plans/done/TRACING_PERFORMANCE_IMPROVEMENT.md) - Done plan to make terminal tracing cheap enough to leave on.
* [Transparent menu and tabs](plans/done/TRANSPARENT_MENU_AND_TABS.md) - Done: menu bar and tabs follow the window transparency.
* [Spurious SGR underline](plans/done/UNDERLINE_SGR_DISPLAYED_WHEN_SHOULDNT_BE.md) - Fixed bug in the retired emulator: double underlines drawn under all text.
* [Window border and menu](plans/done/WINDOW_BORDER_AND_MENU.md) - Done plan for terminal window border and menu styling.
* [Window size snapping](plans/done/WINDOW_SIZE_SNAPPING.md) - Done: window sizes snap to whole cells.
