---
type: Known Issues
title: Known issues
description: Faults left open, how to see each, what is known and the next step.
tags: [known-issues, spacecat-spiff, thug-life]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T14:45:00Z }
status: stable
---

# The game ends with a fatal error after Thug Life was used

* **What one sees**: nothing in play. After quitting, the process ends with `Fatal error. 0xC0000005` in its output, and
  the game leaves an `abnormal-exit` log.
* **See it**: run `thug-life`, stop the game and read `.harness/runs/<instance>.stdout.log`.
* **Why**: StarMap unloads mods after the game has shut down its renderer. `ThugLifeQuadRenderer.Dispose`
  (`shared/ThugLife`) then frees its vertex buffer through a Vulkan allocator that is gone; its `try`/`catch` cannot
  catch an access violation.
* **Since**: before KSA 2026.12.16.6121; a 6067 log of 2026-12-12 has the same error and stack.
* **Next**: in `shared/ThugLife`, skip freeing GPU resources when the renderer is already gone (unscience shares the code).
