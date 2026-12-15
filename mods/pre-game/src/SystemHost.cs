using System;
using System.Collections.Generic;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame;

/// <summary>
/// Starts pre-game's systems one by one and stops them in reverse. A system whose start throws is rolled back with its
/// own Stop and left as it reports itself (Unavailable); the others carry on. Main thread only; no game types.
/// </summary>
public sealed class SystemHost(IReadOnlyList<ISystem> systems, Action<string> log)
{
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
                log($"{system.Id}: failed to start, switched off: {ex.Message}");
                try { system.Stop(); }
                catch (Exception stop) { log($"{system.Id}: rollback failed: {stop.Message}"); }
            }
        }
    }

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
}
