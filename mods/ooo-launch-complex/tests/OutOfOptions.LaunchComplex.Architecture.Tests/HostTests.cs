using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Architecture.Tests;

internal static class HostTests
{
    public static void Host_rolls_back_a_system_that_throws_and_starts_the_rest()
    {
        var first = new FakeSystem("first");
        var broken = new FakeSystem("broken") { FailWith = "no hook" };
        var last = new FakeSystem("last");
        var careless = new FakeSystem("careless") { FailWith = "patch target gone\nat Harmony...", ReportsOwnFailure = false };
        var log = new List<string>();
        var host = new SystemHost([first, broken, careless, last], log.Add);

        host.StartAll();

        Check.Equal(SystemState.Running, first.State, "first");
        Check.Equal(SystemState.Running, last.State, "the system after the broken one");
        Check.Equal(SystemState.Unavailable, broken.State, "broken");
        Check.Equal(1, broken.Stops, "the broken system's rollbacks");
        Check.Equal(SystemState.Unavailable, host.StateOf(broken), "the host's view of broken");
        Check.Equal(SystemState.Unavailable, host.StateOf(careless), "a failed system that does not say so itself");
        Check.Equal("careless could not start: patch target gone", host.ProblemOf(careless), "its problem, one line");
        Check.Equal("no hook", host.ProblemOf(broken), "a system's own problem line is kept");
        Check.Equal(SystemState.Running, host.StateOf(first), "the host's view of a running system");
        Check.Equal<string?>(null, host.ProblemOf(first), "a running system has no problem");
        Check.That(log.Any(l => l.Contains("broken", StringComparison.Ordinal) && l.Contains("no hook", StringComparison.Ordinal)),
            "the failure is logged with the system and the reason: " + string.Join(" | ", log));

        host.StopAll();
        Check.Equal(SystemState.Stopped, first.State, "first after StopAll");
        Check.Equal(SystemState.Stopped, last.State, "last after StopAll");
        Check.Equal(SystemState.Unavailable, broken.State, "broken after StopAll");
        Check.Equal(SystemState.Unavailable, host.StateOf(careless), "careless after StopAll");
        Check.That(last.StoppedAt < first.StoppedAt, "systems stop in reverse order");
        host.StopAll();
        Check.Equal(1, first.Stops, "a second StopAll stops nothing again");
    }

    private static int _clock;

    /// <summary>A system that can be told to fail on start, and keeps <see cref="SystemState.Unavailable"/> after its rollback.</summary>
    private sealed class FakeSystem(string id) : ISystem
    {
        public string? FailWith { get; init; }
        public bool ReportsOwnFailure { get; init; } = true;
        public int Stops { get; private set; }
        public int StoppedAt { get; private set; }
        public string Id => id;
        public string Title => id;
        public SystemState State { get; private set; }
        public string? Problem { get; private set; }

        public void Start()
        {
            if (FailWith != null)
            {
                if (ReportsOwnFailure)
                {
                    State = SystemState.Unavailable;
                    Problem = FailWith;
                }
                throw new InvalidOperationException(FailWith);
            }
            State = SystemState.Running;
        }

        public void Stop()
        {
            Stops++;
            StoppedAt = ++_clock;
            if (State == SystemState.Running) State = SystemState.Stopped;
        }
    }
}
