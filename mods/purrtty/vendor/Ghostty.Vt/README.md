# Ghostty.Vt (vendored)

This directory is a **vendored, owned** copy of the managed `Ghostty.Vt` binding from
[`libghostty-vt-dotnet`](https://github.com/deblasis/libghostty-vt-dotnet), the unofficial
.NET bindings for **libghostty-vt** — the standalone VT engine extracted from
[Ghostty](https://github.com/ghostty-org/ghostty).

purrtty delegates all terminal emulation to this engine. We vendor the binding (rather than
consume the NuGet package) so we can extend it at the source: configurable scrollback,
selection (gesture / per-row / format), default cursor style & blink, and the render-hot frame
read path in `src/RenderState.FrameReader.cs` — dirty-flag consumption
(`ghostty_render_state_set` / `ghostty_render_state_row_set`), a forward-only
`RenderFrameReader` (one reused cells handle, ~2 native calls per cell), `RawCell` (managed
bit-decode of the packed `page.Cell` u64), UTF-8 grapheme reads, and `RawCellLayout.Validate()`
(runtime cross-check of the decode against `ghostty_cell_get`; **must pass after any libghostty-vt
version bump** — it runs once at startup and as a test).

## Provenance

| Item | Value |
|---|---|
| Binding upstream | `deblasis/libghostty-vt-dotnet` |
| Binding commit | `68e8b3e75d612e2e658d18d9e9982b1f857f50f0` |
| Native engine | libghostty-vt, the official release in [`libghostty-vt.env`](./libghostty-vt.env) (currently **1.0.2**, stable C ABI since 1.0.0) |
| Native source | `https://release.files.ghostty.org/libghostty-vt/<version>/libghostty-vt-<version>.tar.gz` + `-deps.tar.gz`, SHA-256 pinned |
| Built with | the Zig version pinned in `libghostty-vt.env` (1.0.x needs Zig 0.17), all three RIDs cross-compiled from one host by [`build-native.sh`](./build-native.sh) |
| Local patches | none: the three pre-GA purrtty patches (kitty pin untracking, zlib decode, APC bulk lane) all landed upstream before 1.0 |
| Binding ported to the 1.0 ABI | 2026-12-06 (from the pre-GA `c22df09da` + patches build vendored 2026-07-02) |

The managed sources under `src/` were copied from the upstream `src/Ghostty.Vt/`, retargeted
to `net10.0` (purrtty's TFM), with purrtty-specific additions marked in-file as
"purrtty addition" and behavioral fixes to upstream code marked "purrtty fix".

### Divergence from upstream (a fork in all but name)

The vendored copy has diverged substantially and deliberately; treat upstream as a
reference, **never** re-vendor wholesale (it would revert the fixes below). Grep for
`purrtty addition` / `purrtty fix` to find every divergence in-file. The load-bearing fixes:

- **Encoders return owned bytes** (`KeyEncoder`/`MouseEncoder.Encode`): upstream returned a
  span into a dead stackalloc — a use-after-scope the caller read as clobbered stack.
- **`KeyEvent.Text` keeps a persistent pin**: the native event stores the raw utf8 pointer
  and reads it at encode time; upstream's pin ended at the setter's return (GC could move or
  collect the array before the read). `Text = null` also clears the native pointer now.
- **Enquiry/Xtversion reply pins** (`Terminal.PinReply`): same lifetime class — the native
  side reads the returned buffer after the managed callback returns.
- **`Paste.Encode` copies to a mutable scratch**: `ghostty_paste_encode` rewrites its input
  in place, and the caller's span may point at read-only memory (u8 literals).
- **`MouseEvent.Modifiers` marshals as u16**; double-free guards on `KeyEvent`/`MouseEvent`
  re-dispose; `MaxScrollback` plumbed (upstream hardcoded 1000 **bytes** — effectively none).
- **Kitty graphics binding is restored** (`KittyGraphics.cs` + `KittyImage*`/`KittyPlacementLayer`
  enums + the `ghostty_kitty_graphics_*` P/Invokes). It was deleted as dead code in 91fedcf and
  rewritten clean against the headers (`include/ghostty/vt/kitty_graphics.h`): a reusable
  `KittyPlacementCursor` (Reset/MoveNext/Current using `placement_render_info`, plus GetImage /
  CopyImageData / **HashImageData** — an FNV-1a-64 content hash over the engine's stored payload,
  no copy, the change signal for video-style same-id re-transmits; the payload *length* is not
  usable, see repo gotcha 33). Read-only — the engine parses/stores graphics inside VTWrite;
  there is no command-injection API. Enums (`KittyImageFormat`/`Compression`/`PlacementLayer`)
  are 0-based C enums; the placement-iterator layer filter is a `GhosttyImageLayer` bit mask.
  Since 1.0 the engine stores only fully decoded pixels (`IMAGE_DATA_PIXELS`, a `GhosttyString`;
  zlib is inflated at transmission) and re-transmitting an image id deletes that id's placements,
  as the kitty spec requires. **Fixed native bug (pre-GA builds):** committing a kitty `o=z`
  (zlib) payload of compressible data memory-corrupted inside `VTWrite` (gotcha 34).
  `ZlibRealFrame_DecodesToGroundTruth` is the standing regression gate.
- **`KeyEvent.UnshiftedCodepoint` is bound and set for printable keys.** The kitty keyboard
  protocol encoder builds `CSI <code>;<mods>u` from it (no `key.codepoint()` fallback, unlike
  legacy) and emits **nothing** without it — so a Ctrl/Alt+letter dropped silently for any app
  that enabled the protocol. See `mods/purrtty/docs/gotchas.md` gotcha 3.

**Pruned surface:** binding modules purrtty never calls were removed rather than carried as
freight (OSC/SGR parsers, `Focus`, `SizeReport`, `BuildInfo`,
`Sys`, batch getters, terminal color/pwd/title getters & setters, and enums that had drifted
from the headers). Restore from upstream (then re-verify against the 1.0 headers)
if a feature needs one of them — drifted enums especially must be regenerated from the headers,
not copied back as-is. The deliberately-kept "fully populated" alternates
(`RenderStateRowEnumerator`/`RenderStateCellEnumerator`, `GridRef.GetCell/GetStyle/...`)
stay, per the navigation notes in `mods/purrtty/docs/code-navigation.md`.

> Note: `TerminalOptions.MaxScrollback` is in **bytes**, applied after creation as
> `GHOSTTY_TERMINAL_OPT_SCROLLBACK_MAX_BYTES` (the 1.0 ABI dropped the creation-options struct;
> the engine default is only 10,000 bytes).

## Native library

The binding loads the **shared library** via P/Invoke (`NativeLibraryResolver` resolves
`libghostty-vt.dylib` on macOS, `ghostty-vt.dll` on Windows, `libghostty-vt.so` on Linux). The
binaries are **build outputs, not source**: `native/` is gitignored and filled by
[`build-native.sh`](./build-native.sh), one per RID:

```
native/osx-arm64/libghostty-vt.dylib
native/win-x64/ghostty-vt.dll
native/linux-x64/libghostty-vt.so
native/VERSION            # "libghostty-vt <version> zig <version>"; the script skips a build that matches
```

The csproj fails the build with a pointer to the script when any of them is missing. It copies
**all of them, flat,** into every build output regardless of host OS (the filenames are
platform-distinct, so they coexist), and `NativeLibraryResolver` picks the one matching the
running OS. A build from any host therefore yields one platform-agnostic mod that runs on macOS,
Windows, and Linux. If two RIDs of the same OS are ever added (osx-x64, linux-arm64, ...) the flat
names collide; switch the output to the `runtimes/<rid>/native` layout, which the resolver already
probes.

### Building

```bash
bash mods/purrtty/vendor/Ghostty.Vt/build-native.sh          # from the repository root
```

Needs `curl`, `tar` and the Zig version in `libghostty-vt.env` on `PATH` (or `ZIG=/path/to/zig`;
macOS: `brew install zig`). It downloads the release source and dependency tarballs, checks them
against the pinned SHA-256s, and runs the offline `zig build --system <deps>` packaging build
(PACKAGING-LIBGHOSTTY.md in the tarball) once per target at `ReleaseFast`, `-Dcpu=baseline`,
`-Dstrip=true`. All three targets build from one host in a few minutes; CI does exactly this on
one Linux runner (`.github/workflows/purrtty.yml`, cached on the pin file and script).

- **Baseline CPU, never host-tuned:** a `-mcpu native` build is not portable and was observed to
  access-violate inside `vt_write`; simdutf/highway still dispatch to AVX2 etc. at runtime.
- **Windows uses the `gnu` ABI**, like the official Windows zips (msvc cannot build the C++ deps).
  Upstream also publishes a prebuilt `ghostty-vt-<version>-x86_64-windows-gnu.zip`; we cross-build
  instead so all three libraries come from one source and one toolchain.
- **Linux targets glibc 2.31** (`x86_64-linux-gnu.2.31`, max versioned symbol actually used 2.29 ≈
  Ubuntu 20.04/Debian 11); Zig links its own libc++, so glibc is the only runtime dependency.
- Only the **shared** library is shipped. The build also installs a static library, headers,
  pkg-config and CMake files; none of them can be loaded by a managed plugin.
- There are no upstream Linux or macOS prebuilt shared libraries (the macOS XCFramework is static).

### Upgrading libghostty-vt

1. Take the new version's `SHA256SUMS` from `https://release.files.ghostty.org/libghostty-vt/<version>/`
   (signed with minisign; key on <https://lib.ghostty.org/vt/installing.html>) and update
   `libghostty-vt.env`: version, the two tarball hashes, and the Zig version that release's
   `build.zig.zon` (`minimum_zig_version`) asks for. Use the release tarball, never GitHub's tag
   archive (it lacks the file that selects the library build).
2. `bash mods/purrtty/vendor/Ghostty.Vt/build-native.sh`, then run the full purrTTY test suite.
   `RawCellLayout.Validate()` fails loudly if the packed cell layout changed;
   `ZlibRealFrame_DecodesToGroundTruth` guards the kitty zlib path.
3. Within 1.x the C ABI is stable, so a bump should need no binding change. Read the release notes
   anyway; if a binding enum or struct ever needs re-checking, compare it against the headers in
   the tarball's `include/ghostty/vt/`.
4. Update the provenance table above and the THIRD-PARTY-NOTICES.md version line.

The library is loaded by `src/Native/NativeLibraryResolver.cs` (a purrtty addition) which
resolves the native next to the consuming assembly — necessary inside KSA's plugin
`AssemblyLoadContext`.

## License

The binding is **MIT licensed**. The upstream license is preserved verbatim in
[`LICENSE`](./LICENSE). See also the repo-root `THIRD-PARTY-NOTICES.md`.
