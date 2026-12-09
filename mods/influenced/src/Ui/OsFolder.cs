using System;
using System.Diagnostics;
using System.IO;

namespace MeowSci.Influenced.Ui;

/// <summary>Opens a folder in the operating system's file browser (Explorer, Finder, or the desktop's default).</summary>
internal static class OsFolder
{
    public static bool TryOpen(string path, out string error)
    {
        error = "";
        try
        {
            Directory.CreateDirectory(path);
            var start = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("explorer.exe") { ArgumentList = { path } }
                : OperatingSystem.IsMacOS()
                    ? new ProcessStartInfo("open") { ArgumentList = { path } }
                    : new ProcessStartInfo("xdg-open") { ArgumentList = { path } };
            start.UseShellExecute = false;
            using var process = Process.Start(start);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Could not open {path}: {ex.Message}";
            return false;
        }
    }
}
