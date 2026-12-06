---
type: Plan
title: "Game shell clear vs Ctrl+L"
description: "Done: Ctrl+L clears the screen, clear also wipes scrollback."
tags: [custom-shells, history]
status: deprecated
---

For the custom game shell implementation

* Ctrl+L should CONTINUE to clear the current screen but not erase the historical scrollback buffer
* The "clear" command MUST clear the scrollback buffer and clear the screen (so all data is gone, cursor back to 0,0)
