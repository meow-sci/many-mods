using System;
using System.Collections.Generic;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex;

/// <summary>
/// Starts ooo-launch-complex's systems one by one and stops them in reverse. A system whose start throws is rolled back with its
/// own Stop and is Unavailable from then on in <see cref="StateOf"/>, whatever it says itself; the others carry on.
/// Main thread only; no game types.
/// </summary>
public sealed class SystemHost(IReadOnlyList<ISystem> systems, Action<string> log)
{
    private readonly Dictionary<ISystem, string> _failed = [];
    private bool _started;

    public IReadOnlyList<ISystem> Systems => systems;

    public void StartAll()
    {
        if (_started) return;
        _started = true;
        foreach (ISystem system in systems)
        {
            try
            {
                system.Start();
                log($"{system.Id}: {system.State}");
            }
            catch (Exception ex)
            {
                _failed[system] = FirstLine(system.Problem) ?? $"{system.Title} could not start: {FirstLine(ex.Message)}";
                log($"{system.Id}: failed to start, switched off: {ex.Message}");
                try { system.Stop(); }
                catch (Exception stop) { log($"{system.Id}: rollback failed: {stop.Message}"); }
            }
        }
    }

    /// <summary>The system's state, Unavailable for one whose start failed even if it does not say so itself.</summary>
    public SystemState StateOf(ISystem system) => _failed.ContainsKey(system) ? SystemState.Unavailable : system.State;

    /// <summary>One line for the player, null while nothing is wrong.</summary>
    public string? ProblemOf(ISystem system) => _failed.TryGetValue(system, out string? problem) ? problem : FirstLine(system.Problem);

    public void StopAll()
    {
        if (!_started) return;
        _started = false;
        for (int i = systems.Count - 1; i >= 0; i--)
        {
            ISystem system = systems[i];
            try { system.Stop(); }
            catch (Exception ex) { log($"{system.Id}: failed to stop: {ex.Message}"); }
        }
    }

    private static string? FirstLine(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Split('\n', 2)[0].Trim();
}
