namespace MeowSci.SurfaceMarks;

public enum MarkOwner { Eva, Wheels, Vehicle }

/// <summary>Whole-vessel ownership. A wheel anywhere reserves even belly contacts for the rover.</summary>
public static class ContactPolicy
{
    public static MarkOwner Owner(bool isEva, bool hasWheel) =>
        isEva ? MarkOwner.Eva : hasWheel ? MarkOwner.Wheels : MarkOwner.Vehicle;

    // XML component identity, including third-party packs. No rover assembly reference.
    public static bool IsWheel(string component) => component == "OutOfOptionsWheel";

    // Body-fixed variation survives saves and ring eviction. Preserve the original tread hash.
    public static uint Variation(double x, double y, double z)
    {
        static uint Bits(double value)
        {
            ulong bits = BitConverter.DoubleToUInt64Bits(value);
            return (uint)(bits ^ (bits >> 32));
        }
        unchecked
        {
            uint h = Bits(x) * 73856093u ^ Bits(y) * 19349663u ^ Bits(z) * 83492791u;
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            return h;
        }
    }
}
