using System;
using System.Linq;

namespace MeowSci.PreGame.Architecture.Tests;

/// <summary>Runs every check, or those whose name contains the first argument.</summary>
internal static class Program
{
    private static readonly (string Name, Action Run)[] Checks =
    [
        (nameof(ProjectRules.Contracts_reference_no_project), ProjectRules.Contracts_reference_no_project),
        (nameof(ProjectRules.Physics_references_nothing_of_ours_or_the_game), ProjectRules.Physics_references_nothing_of_ours_or_the_game),
        (nameof(ProjectRules.Complex_core_references_nothing_of_ours_or_the_game), ProjectRules.Complex_core_references_nothing_of_ours_or_the_game),
        (nameof(ProjectRules.No_system_references_another_system), ProjectRules.No_system_references_another_system),
        (nameof(IsolationExamples.Isolation_rule_catches_every_bad_example), IsolationExamples.Isolation_rule_catches_every_bad_example),
        (nameof(ProjectRules.Every_system_has_an_exit_page), ProjectRules.Every_system_has_an_exit_page),
        (nameof(HostTests.Host_rolls_back_a_system_that_throws_and_starts_the_rest), HostTests.Host_rolls_back_a_system_that_throws_and_starts_the_rest),
        (nameof(ClockPaceTests.Lowest_pace_wins_and_disposing_restores_the_next), ClockPaceTests.Lowest_pace_wins_and_disposing_restores_the_next),
        (nameof(ClockPaceTests.No_hold_means_no_limit), ClockPaceTests.No_hold_means_no_limit),
        (nameof(ClockPaceTests.Infinite_pace_is_no_hold), ClockPaceTests.Infinite_pace_is_no_hold),
        (nameof(ClockPaceTests.Tiny_pace_is_raised_to_the_floor_and_zero_is_refused), ClockPaceTests.Tiny_pace_is_raised_to_the_floor_and_zero_is_refused),
        (nameof(RegistryTests.Find_returns_null_after_withdraw), RegistryTests.Find_returns_null_after_withdraw),
        (nameof(CameraLayoutTests.Shared_layout_opens_cameras_without_moving_existing_windows), CameraLayoutTests.Shared_layout_opens_cameras_without_moving_existing_windows),
        (nameof(CameraLayoutTests.Arrange_preserves_manual_size_and_reset_restores_defaults), CameraLayoutTests.Arrange_preserves_manual_size_and_reset_restores_defaults),
        (nameof(CameraLayoutTests.Tight_work_area_prefers_separate_camera_windows), CameraLayoutTests.Tight_work_area_prefers_separate_camera_windows),
        (nameof(CameraLayoutTests.Reopening_camera_reuses_the_available_local_slot_position), CameraLayoutTests.Reopening_camera_reuses_the_available_local_slot_position),
    ];

    private static int Main(string[] args)
    {
        string? filter = args.FirstOrDefault();
        var selected = Checks.Where(c => filter == null || c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        int failed = 0;
        foreach (var (name, run) in selected)
        {
            try
            {
                run();
                Console.WriteLine($"ok   {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        Console.WriteLine($"{selected.Length - failed}/{selected.Length} passed");
        return failed == 0 && selected.Length > 0 ? 0 : 1;
    }
}

/// <summary>A failed expectation.</summary>
internal sealed class CheckFailed(string message) : Exception(message);

internal static class Check
{
    public static void That(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!Equals(expected, actual)) throw new CheckFailed($"{what}: expected {expected?.ToString() ?? "null"}, got {actual?.ToString() ?? "null"}");
    }
}
