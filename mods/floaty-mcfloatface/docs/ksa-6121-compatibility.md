---
type: Compatibility Review
title: KSA 2026.12.16.6121 compatibility review
description: What the KSA 6067 to 6121 upgrade changed for Floaty McFloatface (the RCS puff's no-signal check), what was re-verified and what was checked offline and in game.
tags: [compatibility, ksa-upgrade, floaty-mcfloatface, rcs, comms, shadows]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T15:45:00Z }
status: stable
---

# KSA 2026.12.16.6121 compatibility review (December 24, 2026)

* **Fixed: the RCS puff's signal check.** The game's control tiers are now none, no signal and full: a probe-flown vessel
  without a signal takes no commands at all, where 6067 left it attitude control or its uploaded burns. The puff refuses
  in that one no-signal tier (`RcsPuffer.CanTranslate`) and says so in the game's words. An uncrewed pod without a probe
  core still puffs, as decided ([RCS puff](rcs-puff.md)).
* **Signal Delay** (a game rule, off by default) does not hold a puff back: the puff writes the physics step's inputs,
  not a command buffer. The mod has never modelled that delay.
* **Shadows.** The main view gained screen space shadows and reworked cascades. The cabin seen through the windows, the
  cabin light and the plushies look as on 6067, without speckle; contact shadows differ slightly. The cabin view window gets no screen
  space shadows, so it looks as before.
* **Unchanged**: the stock pod, interior and prop content the mod inherits (the pod's antenna gained power and band
  values, inherited), so the colliders were not regenerated; the debris recipe, viewports, seats and lights.

Checked: Release build, asset, stage and archive checks; in the game every scenario passes ([game tests](game-tests.md)).
The no-signal refusal was seen in the game for the first time, by hand with a scratch craft (`floaty-pod-rcs` with a small probe core and empty seats) behind the Moon: `authority` `NoSignal`, a puff does not fire, it fires with Require Signal off, and stops when the rule comes back; with a crew aboard the same craft keeps full control there.

Touchpoints: [docs/upgrade-ksa/mods/floaty-mcfloatface.md](../../../docs/upgrade-ksa/mods/floaty-mcfloatface.md); the hop
before: [6067 review](ksa-6067-compatibility.md).
