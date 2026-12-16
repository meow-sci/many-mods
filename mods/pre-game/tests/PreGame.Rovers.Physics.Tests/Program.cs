using System.Diagnostics;

namespace MeowSci.PreGame.Rovers.Physics.Tests;

/// <summary>Runs every check, or those whose name contains the first argument. Exit code 1 if any fails.</summary>
internal static class Program
{
    /// <summary>
    /// Faults we know and have not fixed. Their checks keep their limits and still run and report; they do not stop a
    /// release as long as the value is no worse than the one given here. Anything worse fails, and so does a check that
    /// passes again, until its line here is removed. Add a line only with the reason and an entry in docs/rovers/physics.md.
    /// </summary>
    private static readonly Dictionary<string, (double NoWorseThan, string Why)> KnownFaults = new()
    {
        ["Rock_contacts_do_not_jump_near_core_touch"] = (1.5e-3, "one rock in 200 pushes a fine-tread wheel out 1.43 mm deeper than the shortest way (limit 1 mm)"),
        ["Warm_start_changes_only_the_time"] = (1.6e-3, "deep in a shape, the contact's place moves up to 1.53 mm with the memory of the last step (limit 0.1 mm); its depth does not"),
    };

    private static int Main(string[] args)
    {
        string filter = args.Length > 0 ? args[0] : "";
        (string Name, Action Run)[] checks = [.. SoilTests.All, .. TreadTests.All, .. ObstacleTests.All, .. RigTests.All, .. SolverTests.All, .. ObstacleDriveTests.All,
            .. RigBuilderTests.All, .. DriveTests.All, .. CourseTests.All, .. HandOverTests.All];
        int failed = 0, known = 0, ran = 0;
        foreach (var (name, run) in checks)
        {
            if (!name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            ran++;
            var clock = Stopwatch.StartNew();
            try
            {
                run();
                if (KnownFaults.ContainsKey(name))
                {
                    failed++;
                    Console.WriteLine($"FAIL {name}: passes now; remove it from KnownFaults");
                }
                else Console.WriteLine($"ok   {name} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (CheckFailed ex) when (KnownFaults.TryGetValue(name, out var fault) && ex.Value <= fault.NoWorseThan)
            {
                known++;
                Console.WriteLine($"KNOWN FAULT {name}: {ex.Message}. {fault.Why}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {(ex is CheckFailed ? ex.Message : ex.ToString())}");
            }
        }
        Console.WriteLine($"{ran - failed - known}/{ran} passed, {known} known faults, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
