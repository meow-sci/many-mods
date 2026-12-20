using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>
/// A bad value in layout.json or scene.json. <see cref="Path"/> names it the way the file is written
/// (<c>rail.tangent</c>, <c>pieces[3].pos</c>), and the message starts with the file and the path.
/// </summary>
public sealed class SiteDataException(string file, string path, string problem)
    : FormatException(path.Length == 0 ? $"{file}: {problem}" : $"{file}: {path}: {problem}")
{
    public string File { get; } = file;

    public string Path { get; } = path;

    public string Problem { get; } = problem;
}
