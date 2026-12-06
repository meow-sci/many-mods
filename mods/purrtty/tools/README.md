# tools overview

Local helper scripts for purrTTY (release tooling lives in the repository's shared `tools/release/`).

- always run typescript `.ts` files with bun
- the scripts resolve paths relative to `mods/purrtty/` themselves

# script index

- `dotnet-test.ps1` - run dotnet tests.  output sent to .trx file.  hides nearly all output, check status code for success/fail.
  - `-Filter` - passes a `--filter` option to dotnet test
- `test-errors.ts` - checks the results.trx file, on success exit = 0, on error exit = non-zero and test errors are printed.
- `trace.ts` - queries a purrTTY trace database (`bun:sqlite`; `--db`, `--limit`).
