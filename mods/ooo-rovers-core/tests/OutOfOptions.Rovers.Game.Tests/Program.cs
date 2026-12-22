using System.Diagnostics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>Runs every check, or those whose name contains the first argument. Exit code 1 if any fails.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        string filter = args.Length > 0 ? args[0] : "";
        (string Name, Action Run)[] checks = [.. HeightTileTests.All, .. GroundTests.All, .. NearestListTests.All, .. HandOverTests.All, .. ControlTests.All, .. PoseTests.All, .. InspectionTests.All, .. HudTests.All, .. ArchitectureTests.All, .. PartLossTests.All, .. MotorSettingsTests.All, .. SaveFileTests.All, .. ReviewTests.All, .. ClockPaceTests.All, .. CameraLayoutTests.All, .. DesignCatalogTests.All, .. LaunchBoundsTests.All, .. TireTrackTests.All, .. TireTrackSaveTests.All, .. SoundTests.All];
        int failed = 0, ran = 0;
        foreach (var (name, run) in checks)
        {
            if (!name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            ran++;
            var clock = Stopwatch.StartNew();
            try
            {
                run();
                Console.WriteLine($"ok   {name} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {(ex is CheckFailed ? ex.Message : ex.ToString())}");
            }
        }
        Console.WriteLine($"{ran - failed}/{ran} passed");
        return failed == 0 ? 0 : 1;
    }
}
