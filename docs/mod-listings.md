---
type: How-to
title: Mod listings
description: How mod-listings/ turns one data file, each mod's media and its newest stable release into the Borea listing, the forum post and the links to submit them.
tags: [releases, borea, forum, listings]
resource: ../mod-listings/generate.ts
generated: { by: claude-code/opus-5.5, at: 2026-12-13T14:30:00Z }
status: stable
sources:
  - id: notes
    resource: ../mod-listings/reference/notes.md
    title: How to release mods on Borea for KSA (Alex's notes)
  - id: index-contributing
    resource: https://github.com/KSAModding/content-index/blob/main/CONTRIBUTING.md
    title: content-index contributing guide
---

# What it is

A mod reaches players through a forum post and a listing in
[KSAModding/content-index](https://github.com/KSAModding/content-index), the index Borea reads.

| File in `mod-listings/` | Written by | Holds |
|---|---|---|
| `mods.json` | hand | every mod's name, texts, tags, links, loader and `screenshot_count` |
| `<mod_id>/<mod_id>.toml` | generator | the Borea listing, to submit as `listings/<mod_id>.toml` |
| `<mod_id>/forum.bbcode` | generator | the forum post |
| `links.md` | generator | per mod: the link that opens the Borea PR, and what is still missing |
| `reference/` | hand | Alex's original [release notes](../mod-listings/reference/notes.md) and the example [forum post](../mod-listings/reference/forum-post-example.md) and [Borea listing](../mod-listings/reference/borea-listing-example.toml) the formats come from; the generator does not read them |

```sh
node mod-listings/generate.ts             # Node 24 or later, no packages; needs the network
node --test mod-listings/generate.test.ts
```

Never edit a generated file: change `mods.json` or the media and run the generator again.

# Keeping it current

| When | Do |
|---|---|
| A new mod | Add its entry to `mods.json` ([Adding a mod](adding-a-mod.md)); run the generator now, which names what is missing, and again after the first stable release, which writes its files |
| What a mod does, its display name or its tags change | Update `abstract`, `description`, `name` or `tags` in the same change, and run the generator. `name` equals the workflow's `title` |
| Screenshots or the thumbnail change | Follow [Media](#media), set `screenshot_count`, commit the media, then run the generator and commit its output |
| `StarMap.API` moves in `Directory.Packages.props` | Set `loader_min` of every mod with a loader to that version |
| A KSA upgrade | After the upgraded mods' stable releases, run the generator: `game_min` rises, and each listing needs an update PR, because the index stamps later releases with the listing's `game_min`[^index-contributing] |
| Any other stable release | Nothing for Borea. Run the generator when the forum post should show the new version |
| A new forum thread | Set `forum_url`, run the generator |
| A release tag prefix changes | Set `release-tag-prefix` in the mod workflow and `release_tag_prefix` in `mods.json`. Run the generator again after the first stable release under the new prefix, before submitting the listing PR |
| The index changes its format or limits | Change `generate.ts` and its test, then this page |

An agent edits `mods.json`, runs the generator and its test, commits, and tells Alex what `links.md` now asks for.
Alex posts on the forum and opens the Borea PRs, or tells the agent to. The texts are public: write them for
players, from what the mod's README says it does.

# Where the values come from

* **Version, release link and date**: the newest stable GitHub release tagged `<release_tag_prefix>X.Y.Z`.
  During a prefix change, the generator can preview the listing from the last stable release under the original prefix,
  while `links.md` records the new stable release still needed before the PR.
* **KSA version** (`game_min` and the forum post): the pin in `build/ksa-game-assemblies.env` at that release's tag.
* **New listing or update**: whether the index's main branch has `listings/<mod_id>.toml`.
* **Everything else**: `mods.json`. `abstract` starts with "A", "An" or "The", because the forum post says
  "<name> is <abstract>". `description` is a list of lines and may use Markdown headings, paragraphs, `- ` bullets and `**bold**`.
  `loader_id` and `loader_min` are `null` for a mod without code. `required_dependencies`, when present, names the Borea mod IDs
  that must be installed with the mod. Set it for required asset dependencies that the index cannot derive from StarMap.
  `forum_post_id` optionally names another mod's `mod_id` with the same `forum_url`, so `links.md` directs both listings to the shared post.

Each mod has two ids in `mods.json`. `id` is the folder under `mods/` and the workflow, always
lowercase kebab-case. `mod_id` is the installed folder, project `ModId` and ZIP name, and therefore the Borea id and the
name of everything the generator writes. They are the same for every mod but purrTTY (`purrtty` and `purrTTY`); a new mod gets no such exception.

The generator stops when `mods.json` misses a mod, when `id` does not match the folder and workflow, or
when `mod_id` does not match the workflow's `mod-name` (its `mod-id` when it sets none) and the entry project's `ModId`.
`release_tag_prefix` must match the workflow's `release-tag-prefix` (default `<id>-`), and no mod's prefix may start
with another mod's prefix.
The manifest `name` must also equal `mod_id` by default. An entry project with an explicit literal `ModDisplayName`
uses that exact value for its manifest, Borea `name` and release title.

# Media

For a companion video, use [OBS capture with game audio](obs-capture.md). Keep the video separate
from the images the listing generator reads.

| File in `mods/<id>/docs/media/` | Ideal | Borea accepts |
|---|---|---|
| `borea_thumbnail.webp` | 1024x1024 | shorter side 256 to 1024 pixels, longer side at most twice that, 256 KiB |
| `screen1.webp` to `screen<screenshot_count>.webp` | 1920x1080 | up to 2048 pixels a side, 1 MiB each |

The ideal sizes are targets, not rules: the generator reads each file's real size and takes anything Borea accepts.
Do not enlarge a smaller original. Borea shows only the centre square of a thumbnail that is not square.

```sh
cwebp -resize 1024 1024 -q 95 thumb.png -o borea_thumbnail.webp
cwebp -resize 1920 1080 -q 95 screen1.png -o screen1.webp
```

A listing records each image's checksum, so its URL names the commit that last changed the file. Commit the media
first, then run the generator and commit its output. Merge with a merge commit: a squash or rebase leaves the links
pointing at commits that are not on `main`. Missing media is left out of the output and named in `links.md`.

# Submitting a mod

1. Merge the media, run the generator, and post `forum.bbcode` as a new thread.
2. Put the thread's address in `forum_url` and run the generator again. The index refuses a listing without it.
3. Open the mod's link in `links.md`. A new listing opens GitHub's new-file page already filled in. GitHub cannot
   prefill an edit, so for an update replace the whole file with `<mod_id>.toml`.
4. Choose **Propose changes**, then **Create pull request**. The index checks it and merges it by itself. The
   repository topic `ksa-index-alex-sherwin` proves that Alex controls this repository; keep it.

The index picks up later releases by itself. A listing needs a new PR only when its own content changes, which
`links.md` shows.

The formats follow Alex's notes[^notes] and the index's rules[^index-contributing].

[^notes]: How to release mods on Borea for KSA (Alex's notes)
[^index-contributing]: content-index contributing guide
