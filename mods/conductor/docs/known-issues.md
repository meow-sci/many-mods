---
type: Reference
description: Physical constraints, projection limits and session lifetime.
---

# Limitations

* The Legs switch recognizes the stock `LandingLegAnimation` ID. Custom landing legs with a different animation ID are skipped. The dot reports the requested position, not physical ground contact.
* Only vehicle LightModule emitters are listed. Exhaust and other effects are separate. A switch shows the requested state. An enabled light may still have no power, be hidden in IVA or have zero brightness. Local color, brightness and switchless mute settings reset on vehicle reload.

* A small positive command can reach the stock engine minimum. Compare command and throttle in `conductor.state` during a burn. Zero cancels burn time. The HUD shows the requested setting, even when the engine is off. The stock Rocket includes engines with different minima. At a 10% master, a 20% minimum can still produce 20% during a burn. Keep the native minimum and pulse constraints when changing the solver hook.
* KSA calculates burn plans before Conductor applies individual caps. A capped engine can extend a burn. Compare automatic burn timing with all engines linked before relying on a planned duration.
* The schematic uses part bounds. Engines at the same station can overlap in profile. Check the aft view and rotate the camera when the highlighted engine is occluded. The arrow projects the part center without depth testing.
* The percentage is local to a live controller. Save and reload to relink all engines. Any future persistence should account for stage splits and vehicle identity before restoring a setting.
