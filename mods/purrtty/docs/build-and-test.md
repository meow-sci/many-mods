---
type: Validation Guide
title: "Build and test"
description: "purrTTY-specific build facts, the current KSA compatibility baseline, the three-OS CI test matrix, test-writing rules and how the native libghostty-vt is built from the official release."
tags: [build, tests, ci, native]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

# Build and Test — Details

How KSA reference assemblies resolve and how a Release build stages the mod are repository-wide:
see [Build system](../../../docs/build-system.md) and
[Distribution contract](../../../docs/distribution-contract.md). purrTTY's own build facts are in
[Overview](overview.md). Everything below is specific to purrTTY.

## KSA compatibility baseline

Reviewed on **2026-11-25** with the `upgrade-ksa` skill:

- Last validated baseline: **2026.11.16.5901**, assemblies commit `8d2ad13`.
- Target: **2026.11.25.5949**, snapshot commit `618c2a1` (snapshot date 2026-11-25).
  The supplied previous snapshot was the validated 5901 build, and the changelogs chain (5901 → 5949).
- **Verdict: one mechanical fix, now implemented; no KSA API change required one.** The build
  compiled cleanly before any change.
  - KSA rev 5916 can restart the game (`Process.Start` + `Environment.Exit`) when a star-system
    switch would not fit in VRAM. That exit skips `StarMapUnload`.
  - The Unix pty master is now close-on-exec, so shells still get their hangup instead of being
    orphaned (gotcha 16).
- Debug and Release solution builds: **0 warnings, 0 errors**. Full NUnit suite in each
  configuration on macOS arm64: **383 passed, 2 platform skips, 0 failed**. All **six
  Harmony patches** applied offline. Release-policy checks: **10 passed**.
- (Former standalone repository.) Builds were directed to the workspace's `dist/`; no live game
  installation was deployed to. No live GPU session, system switch or StarMap load/unload was
  exercised.

See [the full per-touchpoint review](ksa-5949-compatibility.md) for source references,
render-order/input/identity checks and remaining in-game smoke checks; the
[5801 review](ksa-5801-compatibility.md) documents the patch-probe methodology.

To revalidate against a supplied assembly snapshot (from the repository root):

```bash
KSA_DLL_DIR="/path/to/ksa-game-assemblies/current/dll" dotnet build mods/purrtty/purrTTY.slnx -c Release
KSA_DLL_DIR="/path/to/ksa-game-assemblies/current/dll" dotnet test mods/purrtty/purrTTY.slnx -c Release --nologo -v quiet
```

## CI (`.github/workflows/purrtty.yml`)

Releases follow the repository-wide [release process](../../../docs/releases.md) (tags
`purrtty-2.N.0`, asset `purrTTY-<version>.zip`; the installed folder stays `purrTTY/`) and the
shared [CI workflows](../../../docs/ci-workflows.md). purrTTY adds two jobs before the release job:
a **native** job that runs `vendor/Ghostty.Vt/build-native.sh` once on ubuntu (Zig via
`mlugg/setup-zig`, skipped on a cache hit keyed on `libghostty-vt.env` and the script) and uploads
`purrtty-native`, and a **test matrix** that downloads it and must pass. The release job gets the same
artifact through `_mod-release.yml`'s `pre-build-artifact` input. It runs `dotnet test mods/purrtty/purrTTY.slnx -c Release`
on ubuntu-latest, windows-latest and macos-latest (ARM64, matching the vendored `osx-arm64` lib).
Each runner loads **its own** platform's libghostty-vt from that artifact, so `RawCellLayout.Validate()`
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

## Building the native libghostty-vt

P/Invoke needs the **shared library** (`.dylib`/`.dll`/`.so`). The binaries are **not in git**:
`vendor/Ghostty.Vt/native/` is gitignored and the `Ghostty.Vt` build stops with an error naming the
script below until it is populated. Run it once after a clone (from the repository root; needs
`curl`, `tar` and Zig, version in `libghostty-vt.env`):

```bash
bash mods/purrtty/vendor/Ghostty.Vt/build-native.sh          # all three RIDs, ~1–2 min; no-op when current
bash mods/purrtty/vendor/Ghostty.Vt/build-native.sh --force  # rebuild anyway
```

It downloads the official libghostty-vt release named in `vendor/Ghostty.Vt/libghostty-vt.env`
(source tarball + dependency tarball, both SHA-256 checked), and cross-compiles `osx-arm64`,
`win-x64` and `linux-x64` from the one host with an offline `zig build --system` into
`vendor/Ghostty.Vt/native/<rid>/`, stamped by `native/VERSION`. The csproj copies all three flat into
every build output (the filenames are platform-distinct) and `NativeLibraryResolver` loads the one
matching the running OS. CI runs the same script once on Linux (`native` job in
`.github/workflows/purrtty.yml`, cached on the env file and script) and hands the result to the
test matrix and the release build as an artifact, so no macOS or Windows job builds natives.

Fixed flags (in the script, with reasons): `-Dcpu=baseline` (a host-tuned build is not portable and
was once observed to AV inside `vt_write`; highway/simdutf runtime-dispatch to AVX2 etc. anyway),
`-Doptimize=ReleaseFast -Dstrip=true`, Windows on the `gnu` ABI (as upstream's own Windows zips),
Linux against glibc 2.31. Only the shared library ships, never a static or import lib. Bumping the
version, and what to check after, is in `vendor/Ghostty.Vt/README.md` ("Upgrading libghostty-vt");
`RawCellLayout.Validate()` and the test suite fail loudly if the native layout moved.

