# libghostty-vt natives

The native [libghostty-vt](https://lib.ghostty.org/vt/) libraries the repository ships (today in purrTTY), built
once per upstream version and published as a release of this repository. This folder is both ends:

| File | Side | What |
| --- | --- | --- |
| `libghostty-vt.env` | producer | The upstream release (version, tarball SHA-256s), the Zig version, and the release tag to publish (`NATIVES_RELEASE`). |
| `build-native.sh` | producer | Cross-compiles osx-arm64, win-x64 and linux-x64 from one host with Zig, from the upstream tarballs, unmodified. |
| `.github/workflows/libghostty-vt.yml` | producer | Runs the script on one Linux runner and publishes `<NATIVES_RELEASE>.zip` (+ `.sha256`). |
| `LibGhosttyVt.props` | consumer | The release a build uses (tag + SHA-256); downloads, checks and unpacks it on the first build. |

## Using the libraries in a project

```xml
<PropertyGroup>
  <!-- Only in the one project that carries the libraries in its output. -->
  <LibGhosttyVtCopyToOutput>true</LibGhosttyVtCopyToOutput>
</PropertyGroup>
<Import Project="$(RepoRoot)natives/libghostty-vt/LibGhosttyVt.props" />
```

That project gets `libghostty-vt.dylib`, `ghostty-vt.dll` and `libghostty-vt.so` flat in its output, and so does
every project that references it (purrTTY: `vendor/Ghostty.Vt`, and through it the tests and the game mod). A project
that stages them itself imports the file without the property and uses `@(LibGhosttyVtNative)` (purrTTY's
`purrTTY.GameMod.csproj` adds them as `ModContent`). A plain `dotnet build` is all anyone needs: the first build
downloads the pinned zip from this repository's releases, checks its SHA-256, and unpacks it into
`artifacts/natives/<release>/`; later builds, offline too, reuse that folder. No Zig, script or token.

A mod that uses the libraries lists `natives/libghostty-vt/LibGhosttyVt.props` in its workflow's trigger paths, so
a pin change rebuilds it. Its `THIRD-PARTY-NOTICES.md` covers libghostty-vt and what it statically links (Highway,
simdutf, uucode, Wuffs, translate-c, per the upstream tarball's `deps/libghostty-vt-third-party.json`).

## Upgrading libghostty-vt

1. Edit `libghostty-vt.env`: the version and both tarball SHA-256s from
   `https://release.files.ghostty.org/libghostty-vt/<version>/SHA256SUMS` (signed: `SHA256SUMS.minisig`, key on
   [installing](https://lib.ghostty.org/vt/installing.html)), the Zig release its `build.zig.zon`
   `minimum_zig_version` asks for, and `NATIVES_RELEASE=libghostty-vt-<version>`.
2. Optionally try it first: `bash natives/libghostty-vt/build-native.sh --out /tmp/natives`, then build a consumer
   against it with `dotnet build mods/purrtty/purrTTY.slnx -c Release -p:LibGhosttyVtDir=/tmp/natives` and run its
   tests. Check the binding against the new headers (purrTTY: `mods/purrtty/vendor/Ghostty.Vt/README.md`).
3. Push. `libghostty-vt.yml` builds and, because the tag is new, publishes the release; its notes give the two
   lines for step 4. Any branch may publish: the tag names the upstream version, and the build is the same.
4. Set `LibGhosttyVtRelease` and `LibGhosttyVtSha256` in `LibGhosttyVt.props` and commit with the binding changes.
   That rebuilds and releases the consuming mods.

A published tag is never replaced (consumers pin its hash). A rebuild of the same upstream version with a changed
script or Zig gets a new tag, `libghostty-vt-1.0.2-r2`. Pushing a change while the tag already exists builds only,
with a warning. These releases are not mods: they are published with `--latest=false`, and Borea and the mod
release cleanup match only `<mod-id>-MAJOR.RUN.0` tags, so they never see them.

## Build flags

Fixed in `build-native.sh`: `-Doptimize=ReleaseFast -Dstrip=true`; `-Dcpu=baseline` (a host-tuned build is not
portable, and highway/simdutf runtime-dispatch to AVX2 etc. anyway); Windows on the `gnu` ABI, as upstream's own
Windows zips; Linux against glibc 2.31. Each target builds offline (`zig build --system <deps>`) with a fresh empty
Zig global cache. Only shared libraries ship, never a static or import library. Upstream also publishes a Windows
zip; we cross-build Windows too so all three come from one job and one toolchain.
