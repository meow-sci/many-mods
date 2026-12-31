using System.Numerics;

namespace MeowSci.MagicLegs.Physics;

// Measure the integrated motion, after gravity and the suspension impulses cancel.
internal struct Settling
{
    private float _seconds;

    public bool Update(float dt, int supports, Vector3 linear, Vector3 angular)
    {
        if (supports < 3 || !(dt > 0 && dt <= .1f)
            || !(linear.LengthSquared() < .002f * .002f && angular.LengthSquared() < .001f * .001f))
        {
            _seconds = 0;
            return false;
        }

        _seconds += dt;
        if (_seconds < 1) return false;
        _seconds = 0;
        return true;
    }
}
