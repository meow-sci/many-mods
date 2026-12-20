namespace MeowSci.OutOfOptions.Contracts;

/// <summary>The shared ground-vehicle capabilities of OutOfOptions. Use on the main thread.
/// Rovers and Designs are available from AllModsLoaded, after OutOfOptions has started.</summary>
public interface IOutOfOptionsService
{
    IRoverService Rovers { get; }
    IRoverDesignService Designs { get; }
    IClockPace Clock { get; }
    CameraLayout Cameras { get; }

    /// <summary>Offer ready-made vehicle directories from an absolute Vehicles folder.
    /// Names must be unique across registrations. Dispose the registration to remove its designs.</summary>
    IDisposable RegisterDesignRoot(string directory);
}
