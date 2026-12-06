# Build and Test — Details

## KSA paths (repository Directory.Build.props)

purrTTY builds inside the many-mods monorepo (`mods/purrtty/`). `KSAFolder` — the KSA reference
assemblies (KSA.dll, Brutal.\*.dll, Planet.\*.dll) the projects compile against — resolves, first
match wins: `-p:KSAFolder=...` / an untracked root `Local.Build.props`; the `KSA_DLL_DIR` env var
(what CI uses); a `ksa-game-assemblies` checkout beside the many-mods repository
(`../ksa-game-assemblies/current/dll`). There is no fallback to an installed game. CI's pinned
build is `build/ksa-game-assemblies.env`.

Game references are declared as `<HostAssembly Include="..."/>` items (compile-only; a missing
DLL fails fast with one actionable MSBuild error instead of a CS0246 avalanche).

A Release build of `mods/purrtty/purrTTY.GameMod.csproj` (or the whole `purrTTY.slnx`) writes the
installable `artifacts/stage/purrTTY/` folder and `artifacts/dist/purrTTY-<version>.zip` at the
repository root. It never deploys into a game's mods folder; copy the staged folder yourself.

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

## CI / releases (`.github/workflows/purrtty.yml`)

The workflow runs only when purrTTY's inputs change (`mods/purrtty/**` except `docs/`,
`userland/`, `tools/`; the shared build files; the release tooling). Two stages:

A **test matrix** runs `dotnet test mods/purrtty/purrTTY.slnx -c Release` on ubuntu-latest,
windows-latest, and macos-latest — each runner loads **its own** vendored native libghostty-vt
(linux-x64 / win-x64 / osx-arm64), so `RawCellLayout.Validate()` and the per-OS PTY backends get
real coverage on every platform after a pin bump. Each job checks out `meow-sci/ksa-game-assemblies`
(private; `KSA_GAME_ASSEMBLIES_PAT` secret) at the commit pinned in `build/ksa-game-assemblies.env`.
TRX results are published as per-OS check runs (`dorny/test-reporter`, pinned to the v3 commit SHA
because it holds `checks: write`). `macos-latest` uses ARM64 to match the vendored `osx-arm64` library.

The **release** job (`needs: test`) calls the shared `.github/workflows/_mod-release.yml`: Release
build on Linux, `tools/release/validate-stage.py`, and — on publishing refs — version stamping of
`purrTTY.GameMod.csproj` + `mod.toml`, `tools/release/check-release-archive.py`, publication and
retention:

- `main` → stable `2.${run number}.0` (major from `release-major.txt`), tag `purrtty-<version>`,
  title `purrTTY <version>`, asset `purrTTY-<version>.zip` (+ `.sha256`) holding `purrTTY/`.
- any other branch → the same with `-beta`, marked prerelease. Pull requests and tags build only.
- Keeps the newest 10 stable and 5 beta purrTTY releases; older ones and their tags are deleted.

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

P/Invoke needs the **shared library** (`.dylib`/`.dll`/`.so`). Prebuilt binaries for all three
RIDs are **checked in** at `vendor/Ghostty.Vt/native/{osx-arm64,win-x64,linux-x64}/`; the
`Ghostty.Vt` csproj copies all of them flat into every build output (the filenames are
platform-distinct) and `NativeLibraryResolver` loads the one matching the running OS.

Rebuilding is only needed on a ghostty pin bump. All three targets cross-compile from a single
host with zig 0.15 — full commands, strip step, and gotchas live in
`vendor/Ghostty.Vt/README.md`. The short version:

```bash
export PATH="/opt/homebrew/opt/zig@0.15/bin:$PATH"     # zig 0.15 on this machine
cd /path/to/ghostty                                    # at the pinned commit
zig build -Demit-lib-vt -Dtarget=aarch64-macos -Doptimize=ReleaseFast         # → zig-out/lib/libghostty-vt.dylib (symlink: cp -L)
zig build -Demit-lib-vt -Dtarget=x86_64-windows-gnu -Doptimize=ReleaseFast    # → zig-out/bin/ghostty-vt.dll
zig build -Demit-lib-vt -Dtarget=x86_64-linux-gnu.2.31 -Doptimize=ReleaseFast # → zig-out/lib/libghostty-vt.so.0.1.0 (llvm-strip --strip-debug)
```

Gotchas: never `-mcpu native` (non-portable; was observed to AV inside `vt_write` — the SIMD deps
runtime-dispatch to AVX2 etc. anyway); Windows must use the `gnu` ABI (msvc fails to compile the
highway/simdutf C++ deps); vendor **only** the shared library — never `ghostty-vt-static.lib` or
the import lib `ghostty-vt.lib` (not loadable at runtime); after a bump run the test suite
(`RawCellLayout.Validate()` fails loudly if the native cell layout changed). The native lib is
**pinned, not forked** (current pin recorded in `vendor/Ghostty.Vt/README.md`).
