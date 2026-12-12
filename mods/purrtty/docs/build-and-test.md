---
type: Validation Guide
title: "Build and test"
description: "purrTTY-specific build facts, the current KSA compatibility baseline, the three-OS CI test matrix, test-writing rules and where the native libghostty-vt and fontstack libraries come from."
tags: [build, tests, ci, native]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

# Build and Test — Details

How KSA reference assemblies resolve and how a Release build stages the mod are repository-wide:
see [Build system](../../../docs/build-system.md) and
[Distribution contract](../../../docs/distribution-contract.md). purrTTY's own build facts are in
[Overview](overview.md). Everything below is specific to purrTTY.

## KSA compatibility baseline

Reviewed on **2026-12-11** against the touchpoint map
[`docs/upgrade-ksa/mods/purrtty.md`](../../../docs/upgrade-ksa/mods/purrtty.md), which lists every place
purrTTY meets the game, where to look in the decomp and the upgrade fast path (it replaces the standalone
repository's `upgrade-ksa` skill):

- Last validated baseline: **2026.11.25.5949**, assemblies commit `618c2a1`.
- Target: **2026.12.7.6067**, assemblies commit `c3f0927`; the changelogs chain (5949 → 6067).
- **Verdict: one mechanical fix, now implemented; no KSA API change required one.** The build
  compiled cleanly before any change.
  - KSA rev 6016 renders experimental vessel cubemap reflections through six `ReflectionProbe`
    viewports that run the translucency pass; in-world panels now skip them.
  - The main depth is `D32SFloatS8UInt` since rev 6035; the panel scope binds depth only and is valid.
- Release solution build: **0 warnings, 0 errors**. NUnit suite on Windows 11: **537 passed,
  16 Unix-only skips, 0 failed**. All **ten Harmony patches** applied offline against 6067. Stage
  validation passed.
- In game on Windows 11: smoke, terminal, world, kitty and profiler scenarios passed with a clean log;
  `flat-terminals-1` loads and its status lights and screen terminal work. The kFS-editor key isolation was
  not exercised (see [Testing in the game](game-tests.md) and the review).

See [the full per-touchpoint review](ksa-6067-compatibility.md) for source references; older reviews:
[5949](ksa-5949-compatibility.md), [5901](ksa-5901-compatibility.md), [5801](ksa-5801-compatibility.md).

To revalidate against a supplied assembly snapshot (from the repository root):

```bash
KSA_DLL_DIR="/path/to/ksa-game-assemblies/current/dll" dotnet build mods/purrtty/purrTTY.slnx -c Release
KSA_DLL_DIR="/path/to/ksa-game-assemblies/current/dll" dotnet test mods/purrtty/purrTTY.slnx -c Release --nologo -v quiet
```

## CI (`.github/workflows/purrtty.yml`)

Releases follow the repository-wide [release process](../../../docs/releases.md) (tags
`purrtty-2.N.0`, asset `purrTTY-<version>.zip`; the installed folder stays `purrTTY/`) and the
shared [CI workflows](../../../docs/ci-workflows.md). purrTTY adds one job before the release job: a **test matrix** that
must pass. It runs `dotnet test mods/purrtty/purrTTY.slnx -c Release`
on ubuntu-latest, windows-latest and macos-latest (ARM64, matching the vendored `osx-arm64` lib).
Each runner loads **its own** platform's libghostty-vt from the pinned release, so `RawCellLayout.Validate()`
and the per-OS PTY backends get real coverage on every platform after a libghostty-vt bump. TRX results are published
as per-OS check runs (`dorny/test-reporter`, pinned to a commit SHA because it holds `checks: write`).
The trigger paths exclude `docs/`, `userland/` and `tools/`.

Releases up to `v1.86.0` came from the former `meow-sci/purrtty` repository and its own scripts.

## Testing

The terminal-emulation behavior is **trusted to libghostty-vt** and is not re-tested. The tests
cover purrtty's **integration** with the engine.

`purrTTY.Terminal.Tests` (NUnit) validates frame production, theming, selection, the OSC
sidecar (incl. split-chunk/ST framing, the clipboard-query path, oversize-discard, and CAN
abort), key/mouse encoding, bracketed paste, DSR replies, scrollback, the DEC 2026 hold +
safety timeout, the session-wiring data flow and `SessionManager` lifecycle
(configurator-before-publication, restart reuse — driven through a registered headless custom
shell), the `CustomShellPtyBridge` adapter contract, and the PTY input contracts
(`PtyInputContractTests`: Windows argv quoting, Unix discrete-argv + `Auto` resolution, and
`PtyInputQueue` ordering/overflow/failure/stuck-writer semantics — pure logic, runs on every
host OS). `UnixProcessManagerTests` exercises the POSIX pty backend against real `/bin/sh`
children (output, exit codes, pty echo, initial winsize, working directory, shell detection);
it runs on macOS (dev) and linux-x64 (CI) and self-skips on Windows — this is the pre-player
coverage for Linux shell launching. `ConPtyProcessManagerTests` is its Windows twin (real
cmd.exe under ConPTY; pins the unified fast-exit contract — spawn-then-die reports once via
`ProcessExited` with the real code, never as a start failure — and the dying shell's tail
output being flushed); it runs on the windows-latest CI leg and self-skips elsewhere. `purrTTY.CustomShellContract.Tests` +
`purrTTY.CustomShells.Tests` cover the custom-shell layer (incl. the Brutal-version-sensitive
`OnConsolePrint` capture, exercised against the real `ImColor8`/`ConsoleWindow` color fields).
`purrTTY.Display.Tests` covers the pure-logic display pieces headlessly: theme TOML round-trip,
all 18 bundled schemes parse, theme-override clamping, and `AtomicFile`.

### Tests must be quiet by default (MUST)

A test that passes or skips must produce **zero output** — no stdout/stderr, no recorded test
messages. Test-run output is read by CLIs, CI logs, and AI assistants; per-test chatter bloats
that context on every run while carrying no information (a 2026-06 pass removed all of it).
Concretely:

- **Never `Assert.Pass("message")`.** It records the message as test output on every run. For
  "does not crash" smoke tests, assert the real postcondition (state unchanged, all tasks
  completed) or wrap the act in `Assert.DoesNotThrow(...)` — a test that runs to completion
  passes without any `Assert.Pass`.
- **Skip silently: `Assert.Ignore()` with no message,** with the reason as a code comment at the
  ignore site (the recorded message prints on every skipped run — e.g. the Windows CI runner
  printed the POSIX-skip reason on all of `UnixProcessManagerTests`). The skipped test's *name*
  still appears in results; that plus the comment is enough to diagnose.
- **No `Console.Write*`/`TestContext.WriteLine`/`TestContext.Progress` on success paths.**
  Diagnostic detail belongs in the assertion *failure message* (the optional last argument of
  `Assert.That`), which is printed only when the assertion fails — that is the one place to be
  generous with context (include the observed state, like `WaitForOutput`'s "Output so far").

### No fixed sleeps in tests (MUST)

Never use a bare `Task.Delay`/`Thread.Sleep` to "give async work time to finish" before
asserting. A 2026-06 cleanup removed ~400 such sleeps (≈26 s of pure dead time per run — the
custom-shell suites went from ~31 s to <0.5 s) with zero assertion changes; do not reintroduce
the pattern. It is both slow (the sleep always runs in full) and flaky (a loaded CI runner can
need longer than the guess). Synchronize on the actual completion signal instead:

- **Know what is already synchronous.** `BaseLineBufferedShell.WriteInputAsync` processes input
  fully before returning — line buffer, cursor, history, and command execution are assertable
  immediately, no wait at all. Only **output delivery** is async (queued to a channel, pumped to
  `OutputReceived` on a background task). `BaseChannelOutputShell.StopAsync` drains that pump
  before returning, so post-stop output/`Terminated` assertions also need no wait.
- **Channel-output shells: flush with a sentinel.** The test-shell subclasses in
  `BaseLineBufferedShellTests` and `GameConsoleShellTests` have `FlushOutputAsync()`: queue a
  unique zero-length sentinel via `QueueOutput` and await its `OutputReceived` event — the pump
  is single-reader FIFO, so the sentinel arriving proves every earlier output was delivered.
  Reuse/copy it for new channel-shell fixtures. Two rules: collectors must skip zero-length
  events (so the sentinel can't pollute captured output/`LastOutputType`), and never flush after
  `StopAsync` (channel completed — the sentinel would never arrive; no wait is needed there anyway).
- **Waiting for an event or a count:** block on the signal with a generous timeout —
  `ManualResetEventSlim`/`CountdownEvent`/`TaskCompletionSource` + `Wait(timeout)`/`WaitAsync`
  (see `BaseChannelOutputShellTests`), or a bounded poll-until-condition loop
  (`WaitForCapturedCountAsync` in `BaseChannelOutputShellTypedOutputTests`). The timeout is a
  failure bound, not a wait: tests pass as fast as the code runs and only burn time when broken.
- **Legitimate fixed delays** are only the polling *interval inside* a deadline-bounded
  condition loop — required when no completion signal exists, e.g. waiting on a real external
  process (`UnixProcessManagerTests.Harness.WaitForOutput` polls every 25 ms against live
  `/bin/sh` output, 10 s deadline) — or a test whose *subject* is timeout behavior itself
  (`StopAsync_WithTimeout_CancelsPumpIfNotDrained`). If you believe a new fixed sleep is
  justified, document the reason in a comment at the sleep site.

## The native libghostty-vt

P/Invoke needs the **shared library** (`.dylib`/`.dll`/`.so`). Nothing to do: the binaries are not in
git, and the first build downloads the repository's `libghostty-vt-<version>` release pinned in
`natives/libghostty-vt/LibGhosttyVt.props`, checks its SHA-256 and unpacks it into
`artifacts/natives/<release>/{osx-arm64,win-x64,linux-x64}/`. Later builds, offline included, reuse it;
a pin change fetches the new one. The `Ghostty.Vt` csproj copies all three flat into every build output
(the filenames are platform-distinct) and `NativeLibraryResolver` loads the one matching the running OS.
CI builds the same way, so the test matrix and the release ship the exact published bytes.

The release itself is built by `natives/libghostty-vt/` (`build-native.sh`, run on Linux by
`.github/workflows/libghostty-vt.yml`); its README has the build flags and the bump procedure. To test a
libghostty-vt bump before publishing it, cross-build locally (needs Zig) and point the build at it:

```bash
bash natives/libghostty-vt/build-native.sh --out /tmp/natives
dotnet test mods/purrtty/purrTTY.slnx -c Release -p:LibGhosttyVtDir=/tmp/natives
```

`RawCellLayout.Validate()` and the test suite fail loudly if the native layout moved.

## The native fontstack (FreeType + HarfBuzz)

The text renderer ([Text renderer](text-renderer.md)) needs the repository's `fontstack` library
(`libfontstack.dylib`, `fontstack.dll`, `libfontstack.so`), pinned as `fontstack-<versions>` in
`natives/fontstack/FontStack.props`. It works like libghostty-vt: `TerminalKit.Text` downloads, checks
and unpacks the pinned release on the first build and carries all three in its output;
`purrTTY.GameMod.csproj` stages `@(FontStackNative)` flat beside the DLLs and `@(FontStackLicense)` in
`third-party-licenses/fontstack/`. `purrTTY.slnx` includes TerminalKit and its `TerminalKit.Text.Tests`,
so `dotnet test mods/purrtty/purrTTY.slnx` and the CI matrix run them on every OS against that OS's
library; `purrtty.yml` triggers on `libs/TerminalKit/**` and `FontStack.props`. To try a local fontstack
build, pass `-p:FontStackDir=<build-native.sh --out folder>`; the bump procedure is in
`natives/fontstack/README.md`.

