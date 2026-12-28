---
type: Reference
description: Physical constraints, projection limits and session lifetime.
---

# Limitations

* A small positive command can reach the stock engine minimum. Compare command and throttle in `conductor.state` during a burn. Zero cancels burn time. Keep the native minimum and pulse constraints when changing the solver hook.
* The schematic uses part bounds. Engines at the same station can overlap in profile. Check the aft view and rotate the camera when the highlighted engine is occluded. The arrow projects the part center without depth testing.
* The percentage is local to a live controller. Save and reload to return to 100%. Any future persistence should account for stage splits and vehicle identity before restoring a setting.
