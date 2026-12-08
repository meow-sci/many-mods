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
| Native engine | libghostty-vt **1.0.2** (stable C ABI since 1.0.0), the official upstream release, unmodified |
| Native build | the repository's `libghostty-vt-1.0.2` release, cross-built on Linux by [`natives/libghostty-vt/`](../../../../natives/libghostty-vt/README.md) and pinned (tag + SHA-256) in its `LibGhosttyVt.props` |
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
- **`KeyEncoder.MacosOptionAsAlt`** (default `True`, upstream engine default false): applied
  with `ghostty_key_encoder_set(OPT_MACOS_OPTION_AS_ALT = 7)` after every `ConfigureFromTerminal`,
  because `set_from_terminal` resets it. Only macOS engine builds read it. See repo gotcha 43.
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
  `ZlibRealFrame_DecodesToGroundTruth` is the standing regression gate. The placement's in-cell
  offset (`PLACEMENT_DATA_X_OFFSET`/`Y_OFFSET`) is read into `KittyPlacementRenderInfo.OffsetX/OffsetY`.
- **`GhosttySys.SetPngDecoder`** binds `ghostty_sys_set(GHOSTTY_SYS_OPT_DECODE_PNG)` and `ghostty_alloc`
  (`NativeMethods.Sys.cs`): the library decodes no PNG itself and rejects `f=100` until a decoder is set.
  The callback is an `[UnmanagedCallersOnly]` static that copies the managed decoder's RGBA into a buffer
  from the library's allocator (which then owns it) and never lets an exception cross the boundary.
- **`KeyEvent.UnshiftedCodepoint` is bound and set for printable keys.** The kitty keyboard
  protocol encoder builds `CSI <code>;<mods>u` from it (no `key.codepoint()` fallback, unlike
  legacy) and emits **nothing** without it — so a Ctrl/Alt+letter dropped silently for any app
  that enabled the protocol. It is set even when `Text` is, as Ghostty does: without it a
  typed key under "report all keys as escape codes" encodes as bare text. See
  `mods/purrtty/docs/gotchas.md` gotchas 3 and 44.
- **`KeyEvent.ConsumedModifiers`** (`ghostty_key_event_set_consumed_mods`) and
  **`Terminal.KittyKeyboardFlags`** (`GHOSTTY_TERMINAL_DATA_KITTY_KEYBOARD_FLAGS`) are bound.
  Shift is consumed when it produced the text, so Shift+W stays `W` under the disambiguate flag;
  the flags tell the frontend when text keys must be sent as key events (gotcha 44).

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
binaries are **not source**: they come from the repository's `libghostty-vt-<version>` release,
which [`natives/libghostty-vt/`](../../../../natives/libghostty-vt/README.md) builds (all three RIDs
cross-compiled with Zig on one Linux runner, from the upstream tarballs) and publishes. This project
imports its `LibGhosttyVt.props` with `LibGhosttyVtCopyToOutput`: the first build downloads the pinned
zip, checks its SHA-256 and unpacks it into `artifacts/natives/<release>/`, so a plain `dotnet build`
needs no Zig and no script; later builds, offline too, reuse it.

The csproj copies **all three, flat,** into every build output regardless of host OS (the filenames
are platform-distinct, so they coexist), and `NativeLibraryResolver` picks the one matching the
running OS. A build from any host therefore yields one platform-agnostic mod that runs on macOS,
Windows, and Linux. If two RIDs of the same OS are ever added (osx-x64, linux-arm64, ...) the flat
names collide; switch the output to the `runtimes/<rid>/native` layout, which the resolver already
probes. Build flags and why (baseline CPU, Windows `gnu` ABI, glibc 2.31, shared library only) are in
the natives README.

### Upgrading libghostty-vt

1. Follow "Upgrading libghostty-vt" in [`natives/libghostty-vt/README.md`](../../../../natives/libghostty-vt/README.md).
   Before publishing, build against a local cross-build with `-p:LibGhosttyVtDir=<dir>` and run the full
   purrTTY test suite. `RawCellLayout.Validate()` fails loudly if the packed cell layout changed;
   `ZlibRealFrame_DecodesToGroundTruth` guards the kitty zlib path.
2. Within 1.x the C ABI is stable, so a bump should need no binding change. Read the release notes
   anyway; if a binding enum or struct ever needs re-checking, compare it against the headers in
   the upstream tarball's `include/ghostty/vt/`.
3. Update the provenance table above and the THIRD-PARTY-NOTICES.md version line, in the commit that
   moves the pin in `LibGhosttyVt.props`.

The library is loaded by `src/Native/NativeLibraryResolver.cs` (a purrtty addition) which
resolves the native next to the consuming assembly — necessary inside KSA's plugin
`AssemblyLoadContext`.

## License

The binding is **MIT licensed**. The upstream license is preserved verbatim in
[`LICENSE`](./LICENSE). See also the repo-root `THIRD-PARTY-NOTICES.md`.
