---
type: Design
title: "Sliced pieces and save games"
description: "Where the meshes of sliced pieces live: in memory only by default, beside each save when the player asks for it; the one version of the mod's save data and how saves of other versions are ignored; how a save loads pieces or goes on without them, and how all of them are deleted."
tags: [slicing, persistence, saves, settings, performance]
---

# Sliced pieces and save games

A cut makes new parts that exist in no content file. KSA writes only their names into a save, so loading that save in a
later session needs the meshes from somewhere.

Until 2026-12-12 every cut wrote a GLB and an XML into the mod's folder `Generated/Slices` for good, and every game start
loaded all of them into memory, whether or not a save used them. The cost only ever grew: a real installation had
281 files with 179 MB, and none of its saves referred to any of them.

# What happens now

| | Save sliced pieces off (default) | on |
|---|---|---|
| A cut or a Furce breakup | writes nothing to disk | writes nothing to disk |
| Saving the game | writes nothing extra | writes `purr2d2-pieces.zip` into the save's folder |
| Loading in the same session | pieces are there: they stay registered until the game closes | same |
| Loading after a restart | the save loads without its pieces | pieces are read from the save's folder |
| Starting the game | loads no pieces | loads no pieces |

The setting is **SLICING > Saved Games > Save sliced pieces** (`SaberSettings.SaveSlicedPieces`), one for all saves. Turning
it on also covers pieces cut earlier in the session, because the file is written from the meshes the game holds. Turning it
off deletes nothing.

# The file

`Persistence/SlicePieceFiles.cs`. `purr2d2-pieces.zip` holds the XML of every generated piece the save refers to and, except
for Furce debris, which reuses meshes of the game, its GLB. Each entry is gzip data of its own, so one damaged piece is noticed by its
checksum and the others still load. It is written under a temporary name and renamed when complete.

It lives in the save's folder because the game treats that folder as one thing: replacing or deleting a save deletes
everything in it, and a copied folder is complete. Nothing has to be counted or collected. Two saves with the same debris
hold it twice.

`RuntimeFragmentAssets.SavePieces` runs on the main thread right after `UncompressedSave.Write` succeeded, packs 32 pieces at
a time in parallel and waits for them. When the game says it has saved, the pieces are on disk, and no open file can get in
the way of the next save. A failure is reported as a warning and leaves a good save without pieces.

# Loading, with or without them

`KittenSaveHooks.Reconstructing` runs before `Universe.DeserializeSave`, with the game's workers joined:

1. `SavedPieceData.Referenced` lists the generated parts in the incoming `UniverseData`.
2. `RuntimeFragmentAssets.RestorePieces` loads the ones this session does not have from the save's file. `FragmentLoader`
   decodes them on worker threads through the game's own loaders, from memory (`MemoryGltf`). Everything a piece refers to is
   looked up before it is registered, and its meshes go into the [slice arena](slice-performance.md), which may grow on the way.
3. `SavedPieceData.Prune` takes the pieces that are still missing out of the data: a vessel whose root is one, else just that
   part with what hangs on it. The game would refuse each such vessel with a red message.

Whatever is wrong (no file, half a file, a damaged or foreign mesh, a missing material, full mesh memory, more than 60
seconds) ends in a line in the log and a save without those pieces. The save on disk is not changed, so pieces that come
back, for instance from a backup, are there at the next load. Parts of other mods are never touched.

# One version for everything in a save

`SaveData.Version` (`Persistence/SaveData.cs`) covers all the mod keeps with a save: `purr2d2.json`, where it is stored as
`SchemaVersion`, and the pieces beside it. It is 2; everything released before 2026-12-12 is 1. There is no conversion.
`KittenSaveStorage.Read` looks at the number first and at nothing else when it is another one:

| The save's version | Saber choices and sliced pieces | Files |
|---|---|---|
| current | loaded | stay |
| older, or no `purr2d2.json` | ignored, as if the mod had stored nothing | the save's `purr2d2-pieces.zip` and the files in `Generated/Slices` of the pieces it names are deleted |
| newer | ignored | stay, for when the mod is updated again |
| unreadable | ignored | stay |

Ignoring pieces means taking them out of the data as below, also when the running session still has them. The game's own save is
not changed; the next save over it writes the current version. Pieces are only written when `purr2d2.json` was.

**Raise the number with every change that makes earlier data wrong or unreadable**, such as a renamed setting in a kitten's
record or another layout of the pieces, instead of writing code that understands both. `tests/fixtures/saved-piece-v2.*` is a
piece as version 2 stores it. `check_fragment_templates.py` fails when it no longer loads, and says to raise the number and how
to write the next example.

# Deleting them

**Delete all saved pieces**, in the same section, shows the size, asks once and deletes `purr2d2-pieces.zip` from every save
folder and all files in `Generated/Slices`. Nothing else in those folders is touched, saves load afterwards without their
pieces, and pieces in the running game stay until it closes. The disk is looked at when the window opens and after a save or
a deletion, not every frame.

# More than 128 pieces in one place

`ConstraintSim.AddVehicle` writes one number per physics body into a buffer made for 128 bodies and never makes it larger
(`BodyTerrainAccumulatedImpulse`, a `CollidableProperty` written by index instead of through `Allocate`). With more
vehicles than that in one physics bubble it writes into foreign memory and the game soon dies with an access violation in
Bepu. `Slicing/PhysicsBodyCapacity.cs` makes room before each body is added. `tools/inspect_host.cs` fails when the game changes this method, which is the
time to see whether the workaround can go.

# Measured

KSA 2026.12.7.6067, AlexPC, profile `low`, a save with 147 pieces (180 MB of meshes as GLB):

- Loading the whole save from disk after a restart: 1.9 s, also with a small arena that had to grow three times.
- Saving: 0.18 s without pieces, 0.32 s with them; the file has 85 MB. Two pieces of a tank take 0.7 MB.

# Tests

- `tests/FragmentContentHostChecks.cs` (`tools/check_fragment_templates.py`), with the real KSA types: the round trip of new
  and Furce pieces, the example of the current version, export from loaded meshes, damaged files and meshes of every kind,
  deletion of everything and of one outdated save's pieces, and pruning.
- `KittenSaveChecks`: pieces follow successful saves only, and are settled before the game rebuilds a save; saves of other versions load
  as if the mod had stored nothing, however broken the rest of the file is.
- `SliceResourceUiChecks`: the setting, the readouts and the confirmation.
- The scenarios `saves`, `saves-restored` and `saves-cleaned` ([game tests](game-tests.md)), with game restarts between them, and
  `saves-outdated`.
