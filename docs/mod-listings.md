---
type: How-to
title: Mod listings
description: How mod-listings/ turns one data file, each mod's media and its newest stable release into the Borea listing, the forum post and the links to submit them.
tags: [releases, borea, forum, listings]
resource: ../mod-listings/generate.ts
generated: { by: claude-code/opus-5.5, at: 2026-12-13T14:30:00Z }
status: stable
---

# What it is

A mod reaches players through a forum post and a listing in
[KSAModding/content-index](https://github.com/KSAModding/content-index), the index Borea reads.

| File in `mod-listings/` | Written by | Holds |
|---|---|---|
| `mods.json` | hand | every mod's name, texts, tags, links, loader and `screenshot_count` |
| `<id>/<id>.toml` | generator | the Borea listing, to submit as `listings/<id>.toml` |
| `<id>/forum.bbcode` | generator | the forum post |
| `links.md` | generator | per mod: the link that opens the Borea PR, and what is still missing |
| `reference/` | hand | Alex's original [release notes](../mod-listings/reference/notes.md) and the example [forum post](../mod-listings/reference/forum-post-example.md) and [Borea listing](../mod-listings/reference/borea-listing-example.toml) the formats come from; the generator does not read them |

```sh
node mod-listings/generate.ts             # Node 24 or later, no packages; needs the network
node --test mod-listings/generate.test.ts
```

Never edit a generated file: change `mods.json` or the media and run the generator again.

# Where the values come from

* **Version, release link and date**: the newest stable GitHub release tagged `<release_tag_prefix>X.Y.Z`.
* **KSA version** (`game_min` and the forum post): the pin in `build/ksa-game-assemblies.env` at that release's tag.
* **New listing or update**: whether the index's main branch has `listings/<id>.toml`.
* **Everything else**: `mods.json`. `abstract` starts with "A", "An" or "The", because the forum post says
  "<name> is <abstract>". `description` is a list of lines and may use paragraphs, `- ` bullets and `**bold**`.
  `loader_id` and `loader_min` are `null` for a mod without code.

The generator stops when `mods.json` misses a mod, or when a mod's id in its folder, `mod.toml`, workflow and tag
prefix is not one lowercase kebab-case id.

# Media

| File in `mods/<id>/docs/media/` | Size | Limit |
|---|---|---|
| `borea_thumbnail.webp` | 1024x1024 | 256 KiB |
| `screen1.webp` to `screen<screenshot_count>.webp` | 1920x1080 | 1 MiB each |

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
   prefill an edit, so for an update replace the whole file with `<id>.toml`.
4. Choose **Propose changes**, then **Create pull request**. The index checks it and merges it by itself. The
   repository topic `ksa-index-alex-sherwin` proves that Alex controls this repository; keep it.

The index picks up later releases by itself. A listing needs a new PR only when its own content changes.
