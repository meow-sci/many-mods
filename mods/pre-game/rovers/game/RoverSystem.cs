using System;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The rovers system (docs/systems/rovers.md). For now it only starts and stops; hooks, the rover service and its
/// clock holds join it in later steps, all undone by <see cref="Stop"/>.
/// </summary>
public sealed class RoverSystem(IContractRegistry contracts, IClockPace clock, Action<string> log) : ISystem
{
    public string Id => "rovers";

    public string Title => "Rovers";

    public SystemState State { get; private set; } = SystemState.Stopped;

    public string? Problem { get; private set; }

    // Kept for the hooks and the service to come; nothing is offered or held yet.
    internal IContractRegistry Contracts => contracts;

    internal IClockPace Clock => clock;

    public void Start()
    {
        Problem = null;
        State = SystemState.Running;
    }

    public void Stop()
    {
        // A failed start will stay Unavailable so the player sees why; only a running system goes back to Stopped.
        if (State == SystemState.Running)
        {
            State = SystemState.Stopped;
            log("rovers: stopped");
        }
    }
}
