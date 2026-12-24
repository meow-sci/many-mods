---
type: Known Issues
title: Known issues
description: Faults left open, how to see each, what is known and the next step.
tags: [known-issues, influenced, shutdown]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T15:30:00Z }
status: stable
---

# The game ends with a fatal error after logos were drawn

* **What one sees**: nothing in play. After quitting, the process ends with `Fatal error. 0xC0000005` in its output, and
  the game leaves an `abnormal-exit` log. When the game stops on an exception of its own, this error hides that exception.
* **See it**: run `lighting`, stop the game and read `.harness/runs/<instance>.stdout.log`.
* **Why**: StarMap unloads mods after the game has shut down its renderer. `BrandingLayer.Dispose` then waits on the
  graphics queue of a device that is gone; its `try`/`catch` cannot catch an access violation.
* **Since**: before KSA 2026.12.16.6121; a log of 2026-12-09 (KSA 5949) has the same error and stack.
* **Next**: release the logo renderer while the game still has its device, as unscience's `GameShutdownPatches` does
  (a first prefix on `Program.Dispose`), or skip freeing GPU resources when the renderer is gone.
