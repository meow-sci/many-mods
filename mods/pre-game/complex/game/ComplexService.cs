using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Complex;

/// <summary>
/// <see cref="ILaunchComplexService"/> over the system's state. Until the platform is in the game it stands in the
/// VAB, empty, and cannot roll; visits wait for the visiting step. Main thread; reads allocate nothing.
/// </summary>
internal sealed class ComplexService(LaunchComplexSystem system) : ILaunchComplexService
{
    private readonly IReadOnlyList<string> _places = system.Scene?.Places.Select(p => p.Id).ToArray() ?? [];

    public LaunchComplexStatus Status
    {
        get
        {
            var run = system.Run;
            if (run == null) return new LaunchComplexStatus(PlatformPlace.AssemblyBuilding, null, 0, false, system.Problem);
            var place = run.State switch
            {
                Core.RunState.AtVab => PlatformPlace.AssemblyBuilding,
                Core.RunState.AtPad => PlatformPlace.LaunchPad,
                Core.RunState.Rolling => PlatformPlace.Rolling,
                _ => PlatformPlace.Stopped,
            };
            return new LaunchComplexStatus(place, null, (float)(run.Length - run.Distance), false, Obstacle());
        }
    }

    public IReadOnlyList<string> Places => _places;

    public event Action<string>? VehicleOnPlatform;

    public event Action<string>? ArrivedAtPad;

    public event Action<string>? LeftPlatform;

    public bool TryRoll(PlatformPlace destination, out string? obstacle)
    {
        obstacle = Obstacle();
        return false;
    }

    public bool TryVisit(string place) => false;

    private string Obstacle() => system.TryGetSite(out _) ? "The platform is not built yet." : system.SiteObstacle;

    // Raised by the platform once it is in the game; kept so the events exist for missions now.
    internal void RaiseVehicleOnPlatform(string id) => VehicleOnPlatform?.Invoke(id);

    internal void RaiseArrivedAtPad(string id) => ArrivedAtPad?.Invoke(id);

    internal void RaiseLeftPlatform(string id) => LeftPlatform?.Invoke(id);
}
