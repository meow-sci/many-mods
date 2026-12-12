namespace MeowSci.TheDish.Core;

/// <summary>
/// When a dish parks itself at the zenith whatever its mode: under power inside an atmosphere (from ignition on the
/// pad to leaving the air), or whenever the dynamic pressure is more than a light breeze. It stays parked until the
/// air has been calm for ten seconds, so a throttled ascent does not wave it about; standing on the ground with the
/// engines off ends it at once.
/// </summary>
public struct FlightStow
{
    /// <summary>Pa: about 13 m/s at sea level.</summary>
    public const double StowPressure = 100.0;

    public const double ReleasePressure = 50.0;

    public const double ReleaseSeconds = 10.0;

    private double _calmSeconds;

    public bool Active { get; private set; }

    public bool Update(double dynamicPressure, bool enginesOn, bool inAtmosphere, bool onGround, double seconds)
    {
        if (onGround && !enginesOn)
            Active = false;
        else if (dynamicPressure > StowPressure || (enginesOn && inAtmosphere))
        {
            Active = true;
            _calmSeconds = 0.0;
        }
        else if (Active)
        {
            // In vacuum there is nothing to wait for; a NaN pressure counts as calm.
            _calmSeconds = dynamicPressure > ReleasePressure ? 0.0 : _calmSeconds + seconds;
            if (!inAtmosphere || _calmSeconds >= ReleaseSeconds) Active = false;
        }
        return Active;
    }
}
