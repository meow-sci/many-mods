# purrTTY bundle log

## 2026-12-11 (console style)

* Every purrTTY dialog is now a window in the game's console style: Theme (LOOK, BEHAVIOUR and MANAGE tabs),
  Layouts, In-World Terminals (TERMINALS and NEW tabs), each terminal's Configure window (TERMINAL and PLACEMENT
  tabs), New Screen Terminal and the Toggle Hot Key modal. They use the shared `ConsoleUi` module; `UI/ImGuiWidgets.cs`
  became `UI/ConsoleForms.cs` and `UI/ConsoleDialog.cs` is new. Added the `purrtty.dialogs` bridge command and the
  `dialogs` scenario. Updated [Code navigation](code-navigation.md), [Architecture](architecture.md),
  [Gotchas](gotchas.md) 24 and [Testing in the game](game-tests.md).

## 2026-12-11 (Mods menu)

* The purrTTY menu now always lives in StarMap's Mods menu (**Mods > purrTTY**, same entries: Toggle
  Terminal, Toggle Hotkey, Create In-Game Terminal…, In-World Terminals…, Layouts…, New Tab, New Window,
  Theme…, Window), drawn by the shared `ModsMenu` module. The ModMenu companion-mod integration
  (`[ModMenuEntry]`, the `ModMenu.Attributes` package and DLL, the `ModLibrary.Find("ModMenu")` probe) and the
  fallback top-level "purrTTY" menu (`Patch02`) are gone. Updated [Code navigation](code-navigation.md),
  [Gotchas](gotchas.md) 21, [How-to](how-to.md) and [Overview](overview.md).

## 2026-12-11

* Reviewed purrTTY against KSA 2026.12.7.6067: added [KSA 6067 compatibility review](ksa-6067-compatibility.md).
  In-world panels no longer draw into the new vessel reflection-probe viewports. The KSA upgrade checklist
  now lives in the repository's touchpoint map, `docs/upgrade-ksa/mods/purrtty.md`, which replaces the
  standalone repository's `upgrade-ksa` skill. Updated [Build and test](build-and-test.md) (baseline),
  [Code navigation](code-navigation.md), [Gotchas](gotchas.md) 32 and [Testing in the game](game-tests.md)
  (Windows run on 6067). The `flat-terminals-1` test craft's portrait terminal is now really switched off
  (`Mode="Off"`).

## 2026-12-07

* purrTTY shows its cost in the game's own profiler (View > Profiler): main-thread rows for the 2D
  windows, their grid draws, the in-world panels' tick, input and draws, the terminal emulator and the
  text renderer, and GPU rows for the windows' and the panels' draws. The in-world tick moved from
  StarMap's `AfterOnFrame` to the end of `Program.PostRender` so it falls inside the profiler's frame.
  Added [Profiling](profiling.md) (with a measured baseline) and the `purrtty.profiler` command and `profiler` scenario; updated
  [Gotchas](gotchas.md) 41, [Code navigation](code-navigation.md), [Text renderer](text-renderer.md)
  and [Testing in the game](game-tests.md).

## 2026-12-06

* In-world terminals can be clicked and typed into with the game UI hidden (F2): they are part of the
  scene, so focus and input no longer stop with the HUD (`InWorldInputPatch`). Updated
  [Gotchas](gotchas.md) 41, [Architecture](architecture.md), [Code navigation](code-navigation.md)
  and [Text renderer](text-renderer.md).
* The Flat Terminal's bezel is about 30% slimmer around the same screen (now 0.272 × 0.221 m
  outside) and its outer corners are small curves instead of deep 45° cuts. The red triangle and the
  status light are a little smaller to fit the slimmer border.
* In-world terminals show again on the macOS port: its overlay optimisation skipped the pass they
  drew in whenever no gizmo was on screen, so every panel was invisible. purrTTY now notices a hook
  that can skip that pass and draws the panels earlier instead. Updated [Gotchas](gotchas.md) 42.
* Added **Create In-Game Terminal…** to the purrTTY menu: pick a craft, one of its Flat Terminal
  screens, the kind of terminal (any shell or game shell), a theme and the columns, and the terminal
  fills that screen exactly, rows matched to its shape. It keeps filling it when the part is scaled
  in the vehicle editor, and its top is always the red marker however the part is mounted
  (`FitScreen`, saved in layouts as `fit_screen`). Copies of one part on a craft are now told apart
  (`TargetPartIndex`, `part_index`). The Flat Terminal's screen opening now has square corners and is
  exactly the panel size, and the model is low poly (chamfered corners, about 110 triangles). Updated
  [How-to](how-to.md#showing-a-terminal-on-a-flat-terminal-part), [Architecture](architecture.md)
  and [Code navigation](code-navigation.md).
* Keys no longer stick in kitty keyboard apps such as terminal-doom: purrTTY now reports key repeats,
  key releases and the modifier keys themselves, and sends typed keys as key events when an app asks
  for every key as an escape code, the same bytes Ghostty sends. Added [Gotchas](gotchas.md) 44.
* Added the Flat Terminal parts (`parts/flat-terminal/`): a 0.28 × 0.23 m surface-mount screen in
  landscape and portrait, each with Charcoal and Beige variants, a small red orientation triangle, a
  native status light (red off, green on; `StatusLightPatch`) and colliders, shipped in the payload
  and listed in `mod.toml` `assets`. Its `purrTTY_Screen_SubPart` is the screen contract in-world terminals bind to (`TerminalScreen`). Added
  the how-to [Showing a terminal on a Flat Terminal part](how-to.md#showing-a-terminal-on-a-flat-terminal-part);
  updated [Overview](overview.md), [Architecture](architecture.md) and
  [Code navigation](code-navigation.md).
* In-world panels show their theme's colours as the 2D window does: their colours go through the
  inverse of KSA's tone mapping (`SceneToneCurve`, `KsaSceneOutput`, TerminalKit's scene output LUT),
  `Brightness` now defaults to 1 and dims, and the main view draws them after bloom (`GizmoPassPatch`).
  Outline anti-aliasing no longer over-blurs panels seen at an angle. The grid keeps the font's
  proportions on the panel, centred with background bars (`PanelFit`); cols x rows never follow the
  panel. Rewrote [Gotchas](gotchas.md) 42; updated [Text renderer](text-renderer.md),
  [Architecture](architecture.md), [Code navigation](code-navigation.md), [How-to](how-to.md) and
  [Testing in the game](game-tests.md).
* macOS shells now get the pty as their controlling terminal, so `/dev/tty` opens (atuin's
  up-arrow search failed with "device not configured: /dev/tty"), ^C and ^Z signal the foreground
  job, and closing the terminal sends SIGHUP. XNU's `posix_spawn` runs file actions before setsid,
  so macOS spawns go through a `/bin/bash` shim. Added the sub-bullet on this to [Gotchas](gotchas.md) 16.
* macOS keys now work like Ghostty: Ctrl+key reaches the shell (Dear ImGui reports Cmd as Ctrl on
  macOS, and the encoder used to send Cmd+L as `^L`), Cmd never reaches the PTY (Cmd+C/V copy and
  paste), and Option is Alt (`macos-option-as-alt = true`). Alt+punctuation now encodes on every
  platform. Option+Left/Right move by word (ESC b / ESC f) and Cmd+Left/Right/Backspace send ^A/^E/^U, like Ghostty. Added [Gotchas](gotchas.md) 43.
* Kitty graphics images are now TerminalKit grid quads, drawn in windows and on in-world panels alike, with
  a texture budget, eviction, resend and immediate freeing of deleted images. Added the
  [Kitty images](text-renderer.md#kitty-images) section, rewrote [Gotchas](gotchas.md) 23 and retired-note 35,
  and added the `purrtty.kitty` command, `purrtty.render` memory figures and the `kitty` scenario to
  [Testing in the game](game-tests.md). `ImageTextureCache` and `KittyImageRenderer` are gone.
* macOS shells now start as login shells through `login(1)`, like Terminal.app and Ghostty, and in
  the home directory. Added the sub-bullet on this to [Gotchas](gotchas.md) 16.
* In-world panels tick from `TerminalMod.OnAfterFrame` (`[StarMapAfterOnFrame]` →
  `InWorldTerminalManager.OnFrame`), so they stay live with the game UI hidden, and draw with
  `InWorldTerminalRecord.Brightness` (default 4) for the HDR scene. Added [Gotchas](gotchas.md) 41 and 42;
  updated [Text renderer](text-renderer.md), [Architecture](architecture.md) and
  [Code navigation](code-navigation.md).
* Added [Text renderer](text-renderer.md): terminal text is drawn by TerminalKit (`libs/TerminalKit`,
  FreeType + HarfBuzz through `natives/fontstack`) in windows and straight into the scene for in-world
  panels. [Architecture](architecture.md), [Code navigation](code-navigation.md), [How-to](how-to.md),
  [Overview](overview.md) and [Build and test](build-and-test.md) no longer describe the deleted
  `FrameGridRenderer`/`FrameFonts` ImGui path, the ImGui-atlas font loading or the off-screen in-world
  path (`OffscreenRenderTarget`, `OffscreenImGuiContext`/`Backend`, `PerFrameRenderer`,
  `SharedQuadResource`). [Gotchas](gotchas.md): 25, 26, 28 and 32 rewritten for the new renderer, 27
  superseded, 35 retired (no kitty images in the world yet), 38 and 39 historical, 40 added (numbers
  kept). The two direct-Vulkan plans moved to Historical (`status: deprecated`), superseded by TerminalKit.
* [Build and test](build-and-test.md): the natives now come from the repository's `libghostty-vt` release, downloaded
  by the build (`natives/libghostty-vt/`), instead of a script and a CI native job.
* Added [Testing purrTTY in the game](game-tests.md): purrTTY's harness bridge commands and its first scenario.
* libghostty-vt 1.0.2 (GA): [Build and test](build-and-test.md) now documents building the natives from
  the official release with `vendor/Ghostty.Vt/build-native.sh` (no checked-in binaries, no patches).
  Gotchas 34 and 36 record the pre-GA fixes as upstream and the new kitty re-transmit rule. Removed the
  empty `plans/GHOSTTY_TODOs.md`.
* Bundle created during the move into many-mods: the former `docs/` and `plans/` became concepts with
  frontmatter (`plans/` now under `docs/plans/`). Added [purrTTY overview](overview.md); the architecture section of the mod's `AGENTS.md` moved into
  [purrTTY architecture](architecture.md). The repository-wide
  build and release material in [Build and test](build-and-test.md) was replaced by links to the root bundle.
  Done, retired and superseded plans are marked `status: deprecated`.
