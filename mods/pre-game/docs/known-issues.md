---
type: Known Issues
title: pre-game known issues
description: Where every open fault and postponed piece of work of pre-game is written down, which to pick first, how to keep the lists, and limits of the game that are not ours to fix.
tags: [issues, pre-game]
generated: { by: claude-code, at: 2026-12-16T18:30:00Z }
status: stable
---

# The lists

| System | List | Worst open point |
|---|---|---|
| Rovers | [rovers/known-issues.md](rovers/known-issues.md) | parked wheels sink too deep on slopes (R1) |
| Launch complex | [complex/known-issues.md](complex/known-issues.md) | at night some lamps burn out to white while other places are nearly black |

For each point they name how to see it, what is known, the files and the next step, so that it can be taken up without asking.

# Pick one

| If you want to | Take |
|---|---|
| turn a red check green | R2 (headless, contacts), R4 (game, `crew`), R6 (game, `ridge`), R13 (game, `moon7`) |
| improve the rover physics | R1, with a patch to start from |
| find out quickly whether something is still wrong | R5, R7 |
| add something players see | dust and wheel tracks (rovers), the lights (launch complex) |
| do an art pass | rovers "Postponed work", launch complex "Models and textures" |

# Keeping them

* An open fault, a check that stays red, work put off and anything claimed but not proven get an entry in the system's list, in the
  commit that leaves them open: what one sees, how to bring it about, what is known and was tried (also what failed), the files, the
  next step.
* The commit that fixes one deletes its entry and sets its row in the system's feature set. History stays in git.
* A new system brings its own `known-issues.md` and a row above.

# Limits of the game (build 2026.12.7.6067)

Not ours. Check them again after a KSA upgrade.

* **G1. The ground drawn on slopes is not the ground touched.** With Terrain Tessellation on, wheels and any other craft can look buried
  or floating. The KSA developers confirmed to the owner on 2026-12-16 that it is expected and cannot be fixed. Explained with numbers
  in [integration](rovers/integration.md), "The ground you see is not the ground you touch".
* **G2. The game can stop when the editor opens on a craft just spawned** ("Collection was modified" in
  `SequencePerformanceList.Compute`). Seen in test runs only; start the run again. Details in the
  [launch complex list](complex/known-issues.md), "Function and proof".
* **G3. The game does not start with a system in which no body has an ocean**, so the launch complex without Earth cannot be tried.
