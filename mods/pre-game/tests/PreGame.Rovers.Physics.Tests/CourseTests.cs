using System.Diagnostics;
using MeowSci.PreGame.Rovers.Lab;

namespace MeowSci.PreGame.Rovers.Physics.Tests;

/// <summary>
/// Every ready-made rover of docs/rovers/parts.md, built from its parts, over every course in rovers/lab/Courses: each
/// gets the verdict its course file expects. The whole suite should take about a minute at most; it fails only at four
/// times that.
/// </summary>
internal static class CourseTests
{
    public static readonly (string, Action)[] All =
    [
        ("Every_ready_made_rover_drives_each_course", Every_ready_made_rover_drives_each_course),
    ];

    private const double TargetSeconds = 60;

    private static void Every_ready_made_rover_drives_each_course()
    {
        var clock = Stopwatch.StartNew();
        var wrong = new List<string>();
        int runs = 0;
        foreach (var course in Course.All())
        {
            foreach (var design in ReadyMade.All)
            {
                var run = CourseRunner.Run(course, design, trace: false);
                runs++;
                Console.WriteLine("     " + run.Line());
                if (run.Expected.Length == 0) wrong.Add($"{course.Name}: no verdict written for {design.Name}");
                else if (!run.AsExpected) wrong.Add($"{course.Name} {design.Name}: {run.Verdict}, expected {run.Expected}");
                if (run.Verdict == "failed") wrong.Add($"{course.Name} {design.Name}: the solver failed");
                if (run.Expected is "stuck" or "rolled" && !course.Why.ContainsKey(design.Name))
                    wrong.Add($"{course.Name}: no physical reason written for {design.Name} to be {run.Expected}");
            }
        }
        double seconds = clock.Elapsed.TotalSeconds;
        Console.WriteLine($"     {runs} runs in {seconds:F1} s (target {TargetSeconds} s)");
        Check.True(wrong.Count == 0, string.Join("; ", wrong));
        Check.Below("seconds for the whole course suite", seconds, 4 * TargetSeconds);
    }
}
