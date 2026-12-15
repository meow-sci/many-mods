using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Architecture.Tests;

internal static class HostTests
{
    public static void Host_rolls_back_a_system_that_throws_and_starts_the_rest()
    {
        var first = new FakeSystem("first");
        var broken = new FakeSystem("broken") { FailWith = "no hook" };
        var last = new FakeSystem("last");
        var log = new List<string>();
        var host = new SystemHost([first, broken, last], log.Add);

        host.StartAll();

        Check.Equal(SystemState.Running, first.State, "first");
        Check.Equal(SystemState.Running, last.State, "the system after the broken one");
        Check.Equal(SystemState.Unavailable, broken.State, "broken");
        Check.Equal(1, broken.Stops, "the broken system's rollbacks");
        Check.That(log.Any(l => l.Contains("broken", StringComparison.Ordinal) && l.Contains("no hook", StringComparison.Ordinal)),
            "the failure is logged with the system and the reason: " + string.Join(" | ", log));

        host.StopAll();
        Check.Equal(SystemState.Stopped, first.State, "first after StopAll");
        Check.Equal(SystemState.Stopped, last.State, "last after StopAll");
        Check.Equal(SystemState.Unavailable, broken.State, "broken after StopAll");
        Check.That(last.StoppedAt < first.StoppedAt, "systems stop in reverse order");
        host.StopAll();
        Check.Equal(1, first.Stops, "a second StopAll stops nothing again");
    }

    private static int _clock;

    /// <summary>A system that can be told to fail on start, and keeps <see cref="SystemState.Unavailable"/> after its rollback.</summary>
    private sealed class FakeSystem(string id) : ISystem
    {
        public string? FailWith { get; init; }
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
                State = SystemState.Unavailable;
                Problem = FailWith;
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
