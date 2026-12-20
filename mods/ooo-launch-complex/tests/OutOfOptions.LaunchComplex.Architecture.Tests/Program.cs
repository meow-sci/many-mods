using System;
using System.Linq;

namespace MeowSci.OutOfOptions.LaunchComplex.Architecture.Tests;

/// <summary>Runs every check, or those whose name contains the first argument.</summary>
internal static class Program
{
    private static readonly (string Name, Action Run)[] Checks =
    [
        (nameof(ProjectRules.Contracts_reference_no_project), ProjectRules.Contracts_reference_no_project),
        (nameof(ProjectRules.OutOfOptions_contracts_are_game_free_and_consumer_imports_only_them), ProjectRules.OutOfOptions_contracts_are_game_free_and_consumer_imports_only_them),
        (nameof(ProjectRules.Complex_core_references_nothing_of_ours_or_the_game), ProjectRules.Complex_core_references_nothing_of_ours_or_the_game),
        (nameof(ProjectRules.No_system_references_another_system), ProjectRules.No_system_references_another_system),
        (nameof(IsolationExamples.Isolation_rule_catches_every_bad_example), IsolationExamples.Isolation_rule_catches_every_bad_example),
        (nameof(ProjectRules.Every_system_has_an_exit_page), ProjectRules.Every_system_has_an_exit_page),
        (nameof(HostTests.Host_rolls_back_a_system_that_throws_and_starts_the_rest), HostTests.Host_rolls_back_a_system_that_throws_and_starts_the_rest),
        (nameof(RegistryTests.Find_returns_null_after_withdraw), RegistryTests.Find_returns_null_after_withdraw),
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
