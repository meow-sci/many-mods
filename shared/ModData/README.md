# Instance data

Use `ModData.csproj` for tools and tests. It builds on .NET 10 without KSA assemblies.
For a mod, import `$(RepoRoot)shared/ModData/ModData.props` to compile the same code into the mod's own assembly. This includes the existing MediaLibrary catalog. If you also need the ImGui picker, link `shared/MediaLibrary/LibraryFileBrowser.cs` separately as Dance Party does. Watch both shared folders in the consumer workflow.

```csharp
using MeowSci.ModData;

var root = ModDataDirectory.Open(KSA.Constants.DocumentsFolderPath, "dance-party");
string settings = root.FilePath("settings.json");
var audio = root.Library("audio", "Dance Party", [".wav", ".mp3", ".ogg", ".flac"]);
audio.EnsureDir();
string[] tracks = audio.Scan();
```

`GetPath(instance, modId)` resolves the absolute path without touching disk.
`Open` creates `<instance>/.mods/<mod-id>/` on demand. `CreateDirectory` returns another directory object so callers can descend one level at a time. Names must be single path components. `ScanFiles` lists direct files by absolute path. Library scans return filenames for the selected extensions and skip dotfiles. Use `Import` for non-overwriting copies.
