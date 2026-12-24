# Changelog

Stable releases of `purrtty`, generated from Conventional Commits (see AGENTS.md).

## 2.84.0 (2026-12-24)

Changes since [`purrtty-2.81.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.81.0...purrtty-2.84.0).

No user-facing changes; rebuilt from the current sources.

## 2.81.0 (2026-12-21)

Changes since [`purrtty-2.80.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.80.0...purrtty-2.81.0).

No user-facing changes; rebuilt from the current sources.

## 2.80.0 (2026-12-19)

Changes since [`purrtty-2.77.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.77.0...purrtty-2.80.0).

No user-facing changes; rebuilt from the current sources.

## 2.77.0 (2026-12-18)

Changes since [`purrtty-2.74.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.74.0...purrtty-2.77.0).

No user-facing changes; rebuilt from the current sources.

## 2.74.0 (2026-12-18)

Changes since [`purrtty-2.71.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.71.0...purrtty-2.74.0).

No user-facing changes; rebuilt from the current sources.

## 2.71.0 (2026-12-12)

Changes since [`purrtty-2.52.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.52.0...purrtty-2.71.0).

### Features

- dialogs in the game's console style (3211495)
- always show the purrTTY menu in StarMap's Mods menu (1f03a0c)
- **blasto:** move the Blasto menu into StarMap's Mods menu (1da4c29)

### Fixes

- keep settings in the game's user-data folder so test instances never touch the player's config (15a37ef)
- keep in-world terminals out of vessel reflections on KSA 2026.12.7.6067 (76fccee)

## 2.52.0 (2026-12-08)

Changes since [`purrtty-2.13.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.13.0...purrtty-2.52.0).

### Features

- purrTTY.Replay, a GPU-free record/replay harness for the terminal and grid (331d99c)
- purrTTY's CPU and GPU costs show in the game's profiler (View > Profiler) (137be1f)
- slimmer Flat Terminal bezel with rounded corners (c7349d8)
- add Create In-Game Terminal for the Flat Terminal screens (0f7ce64)
- give the Flat Terminal a square screen opening and a low-poly body (1e45d7c)
- Flat Terminal in portrait too, with an up marker and a status light (fcf7962)
- in-world terminals snap onto a Flat Terminal's screen (7bbae60)
- add the Flat Terminal, a cockpit-sized screen part (a4e9a73)
- in-world panels keep the font's proportions instead of stretching (ce257d8)
- kitty images on in-world panels, crisp and memory-bounded (fd7046f)
- **terminalkit:** kitty graphics images as grid quads with a texture budget (36e4538)
- crisp GPU text for terminal windows and in-world panels (2fce303)
- **terminalkit:** standalone terminal text engine with FreeType, HarfBuzz and sprite glyphs (d520bb7)

### Fixes

- kitty graphics programs such as kittybrowser draw on Windows (2bba54e)
- full-window kitty images stay sharp on Retina displays (6cc4c33)
- kitty graphics programs such as kittybrowser draw their pages (c08c84e)
- keep 2D and in-world terminal focus exclusive with You Didn't See Anything (4b384a0)
- in-world terminals take clicks and typing with the game UI hidden (414e25c)
- in-world terminals show again on the macOS port (d0bb783)
- the Flat Terminal's up marker is a small inlaid triangle (3d7b27e)
- keys no longer stick in terminal-doom and other kitty keyboard apps (145f3b5)
- in-world panels show their theme colours, without bloom, and stay sharp at an angle (81b6f11)
- Cmd+Left/Right/Backspace send ^A/^E/^U on macOS, like Ghostty (f838973)
- macOS shells get the pty as their controlling terminal (97fd4ec)
- Option+Left/Right move by word on macOS, like Ghostty (285a8ca)
- macOS Ctrl reaches the shell, Cmd never does, Option is Alt (467d37f)
- start macOS shells as login shells via login(1) (d905d05)
- sharp terminal text on every monitor and freed unused font sizes (c850144)
- **terminalkit:** no full redraw on cursor blink, single bold for world text (edf79ef)
- in-world panels stay live with the UI hidden and read as bright screens (6b98053)

## 2.13.0 (2026-12-06)

Changes since [`purrtty-2.10.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.10.0...purrtty-2.13.0).

No user-facing changes; rebuilt from the current sources.

## 2.10.0 (2026-12-06)

Changes since [`purrtty-2.6.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.6.0...purrtty-2.10.0).

### Features

- upgrade the terminal engine to libghostty-vt 1.0.2 (186bf95)

## 2.6.0 (2026-12-06)

Changes since [`purrtty-2.4.0`](https://github.com/meow-sci/many-mods/compare/purrtty-2.4.0...purrtty-2.6.0).

No user-facing changes; rebuilt from the current sources.

## 2.4.0 (2026-12-06)

First release of this mod from the many-mods repository.

### Features

- move purrTTY into mods/purrtty (1be5bbf)
