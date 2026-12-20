using System.Diagnostics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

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
        ("Pulling_away_with_W_does_not_spin_the_wheels", Pulling_away_with_W_does_not_spin_the_wheels),
    ];

    // Speed after 8 s with the traction limit on, before the wheels' speed target was bounded by their ground (6bc0899):
    // no rover may get there later now. Measured with the ramp of that time, the top speed in 4 s, so it is compared with
    // that ramp: the motors' own one is gentler. Rovers missing here reached their set speed.
    private static readonly Dictionary<string, float> SpeedBefore = new()
    {
        ["Hauler luna"] = 4.90f, ["Moon Buggy luna"] = 4.57f, ["Dune Runner luna"] = 4.01f, ["Dune Runner mars"] = 13.36f,
        ["Tank Crawler luna"] = 4.57f,
    };

    /// <summary>
    /// Every ready-made rover on luna, mars and earth pulls away from rest with W's ramp and the traction limit on: at
    /// most 0.3 s over 50 % slip after the first 0.2 s, and as fast after 8 s as before (or at its set speed).
    /// </summary>
    private static void Pulling_away_with_W_does_not_spin_the_wheels()
    {
        var wrong = new List<string>();
        foreach (var design in ReadyMade.All)
        foreach (string body in new[] { "luna", "mars", "earth" })
        {
            var run = CourseRunner.PullAway(design, body, DriveAids.All, fast: false);
            string key = $"{design.Name} {body}";
            Console.WriteLine($"     {key}: over 50 % slip {run.Over50:F2} s, worst {run.Worst:P0}, 8 s: {run.At8:F2} of {run.Set:F2} m/s");
            if (run.Over50 > 0.3f) wrong.Add($"{key}: {run.Over50:F2} s over 50 % slip");
            float least = 0.95f * run.Set, at8 = run.At8;
            if (SpeedBefore.TryGetValue(key, out float before))
            {
                least = before;
                at8 = CourseRunner.PullAway(design, body, DriveAids.All, fast: false, topIn: 4).At8;
                Console.WriteLine($"     {key}: with the top speed in 4 s, 8 s: {at8:F2} m/s, before {before:F2}");
            }
            if (at8 < least) wrong.Add($"{key}: {at8:F2} m/s after 8 s, before {least:F2}");
        }
        Check.True(wrong.Count == 0, string.Join("; ", wrong));
    }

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
                if (run.Expected is not ("" or "pass") && !course.Why.ContainsKey(design.Name))
                    wrong.Add($"{course.Name}: no physical reason written for {design.Name} to be {run.Expected}");
            }
        }
        double seconds = clock.Elapsed.TotalSeconds;
        Console.WriteLine($"     {runs} runs in {seconds:F1} s (target {TargetSeconds} s)");
        Check.True(wrong.Count == 0, string.Join("; ", wrong));
        Check.Below("seconds for the whole course suite", seconds, 4 * TargetSeconds);
    }
}
