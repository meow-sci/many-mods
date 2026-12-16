using System.Diagnostics;

namespace MeowSci.PreGame.Rovers.Physics.Tests;

/// <summary>Runs every check, or those whose name contains the first argument. Exit code 1 if any fails.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        string filter = args.Length > 0 ? args[0] : "";
        (string Name, Action Run)[] checks = [.. SoilTests.All, .. TreadTests.All, .. ObstacleTests.All, .. RigTests.All, .. SolverTests.All, .. ObstacleDriveTests.All,
            .. RigBuilderTests.All, .. DriveTests.All, .. CourseTests.All, .. HandOverTests.All];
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
