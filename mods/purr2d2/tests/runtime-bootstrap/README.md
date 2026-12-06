# Runtime bootstrap regressions

See [the shared policy](../../../../shared/RuntimeBootstrap/README.md). purr2d2 compiles the single
`shared/RuntimeBootstrap/RuntimeBootstrap.cs` through `RuntimeBootstrap.props`; run the regressions from the
repository root with `python3 mods/purr2d2/tools/check_runtime_bootstrap.py --entry-assembly
mods/purr2d2/bin/Release/net10.0/Purr2D2.dll`. The fixture classes are test-only; no fixture DLL or test
source is included in a mod distribution.
