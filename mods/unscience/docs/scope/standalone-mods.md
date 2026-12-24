---
type: Game Integration Scope
title: "Legacy standalone references"
description: "Only Unscience is distributed."
tags: [unscience, scope, game-integration, standalone, mods]
---

# Legacy standalone references

Only Unscience is distributed. BYO Music now implements `ISubmod` and is bundled; its current
integration map is [audio.md](audio.md). The development host still applies shared HotkeyGuard.

The retained `byo-music.lib/MusicPlayer` helper directly uses `ModLibrary.Get<MusicPlayList>(string)`
and `MusicPlayList.PlayMusic(out ChannelWrapper?, ulong delaySamples=0)` (KSA 5402:
`KSA/ModLibrary.cs`, `KSA/MusicPlayList.cs:21`). Both files are byte-identical at 5707
(2026-10-29). It is available to callers but the new panel uses owned FMOD streams. The old SabotageMusic demonstration assets do not drive the distributed UI.

## KSA 6067 → 6121 verification (2026-12-24)

Unchanged at 6121 (checked by reading; the suite builds and its game-free checks pass). Review: [ksa-6121-compatibility](../ksa-6121-compatibility.md).

## KSA 5949 → 6067 note (2026-12-11)

The template-based development hosts (not shipped) install the shared `PartRenderFilter`
(`ksa-abstractions.lib`) from their `Patcher.cs`. On 6067 its exact `Compose*` overload lookup missed the new
`bool inReceivesReflectionProbe` parameter (6016), so the install threw and every later call in the same
`Patch()` was skipped: `blinky/Patcher.cs:14-15` lost `HotkeyGuard`, and `kitchen-sink/Patcher.cs` (after
`CapsuleGlassExperiment.Apply`) lost the G-load protection and IVA camera patches. Fixed with the
five-parameter overload array (F2, see
[pixel-grids-and-render](pixel-grids-and-render.md#ksa-5949--6067-verification-2026-12-11)); no host change.
Verified by the Release build and the game-free
suites only; no host was run in game.
