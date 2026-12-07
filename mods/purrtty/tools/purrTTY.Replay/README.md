# purrTTY.Replay

A dev-only, GPU-free harness for purrTTY's terminal emulator and TerminalKit grid. Not part of any
release.

- `record` runs a command in a real PTY against purrTTY's own `GhosttyTerminalSurface` (so the program's
  queries get exactly the answers they get in game), records every byte to a `.ptyrec` file, and
  snapshots the screen (on `snap` script lines and at the end).
- `replay` feeds a recording back through the surface and `GridBuilder` and snapshots it (at marks, at
  the end, and every `--every` ms of recorded time).

A snapshot is `NAME.png` (the `GridGeometry` the GPU would draw, rasterised on the CPU: backgrounds, atlas
glyphs, kitty image quads) and `NAME.json` (cell size, kitty placements, image quads, screen text).

```sh
dotnet build mods/purrtty/tools/purrTTY.Replay -c Release
R=mods/purrtty/tools/purrTTY.Replay/bin/Release/net10.0/purrTTY.Replay
$R record --cols 160 --rows 48 --seconds 20 --script kb.txt --out kb-google.ptyrec -- kb google.com
$R replay kb-google.ptyrec --every 1000
```

Script lines (times accumulate with `wait`): `wait MS`, `key NAME [shift|ctrl|alt|super]...` (a
`TerminalKey` name), `text STRING`, `click X Y [left|right]`, `move X Y`, `scroll X Y up|down`,
`snap NAME`. X and Y are grid pixels (cell size times cell index).

The font is the bundled Departure Mono; set `PURRTTY_REPLAY_FONT` to use another file. Outline (world)
glyph kinds are not rasterised.
