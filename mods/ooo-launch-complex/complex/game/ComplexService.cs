using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// <see cref="ILaunchComplexService"/> over the system's state: the platform's place and craft
/// (<see cref="Platform.PlatformCarrier"/>), rolling, visits. Main thread.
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
            string? problem = system.PlatformProblem ?? (system.TryGetSite(out _) ? null : system.SiteObstacle);
            return new LaunchComplexStatus(place, Platform.PlatformCarrier.Craft?.Id, (float)(run.Length - run.Distance), problem == null, problem);
        }
    }

    public IReadOnlyList<string> Places => _places;

    public event Action<string>? VehicleOnPlatform;

    public event Action<string>? ArrivedAtPad;

    public event Action<string>? LeftPlatform;

    public bool TryRoll(PlatformPlace destination, out string? obstacle)
    {
        if (system.Run is not { } run)
        {
            obstacle = system.Problem ?? "No layout.";
            return false;
        }
        double target = destination switch
        {
            PlatformPlace.LaunchPad => run.Length,
            PlatformPlace.AssemblyBuilding => 0,
            _ => double.NaN,
        };
        if (double.IsNaN(target))
        {
            obstacle = "The platform rolls to the VAB or the pad.";
            return false;
        }
        return Platform.PlatformCarrier.TryGo(system, target, out obstacle);
    }

    public bool TryVisit(string place)
    {
        try
        {
            Launch.KittenVisits.Visit(system, place);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Raised by the platform (Platform/PlatformCarrier.cs) on the main thread.
    internal void RaiseVehicleOnPlatform(string id) => VehicleOnPlatform?.Invoke(id);

    internal void RaiseArrivedAtPad(string id) => ArrivedAtPad?.Invoke(id);

    internal void RaiseLeftPlatform(string id) => LeftPlatform?.Invoke(id);
}
