namespace MeowSci.SurfaceMarks;

public enum MarkOwner { Eva, Wheels, Vehicle }

/// <summary>Ownership of a single ground contact, independent of other parts on the vessel.</summary>
public static class ContactPolicy
{
    public static MarkOwner Owner(bool isEva, bool isWheelContact) =>
        isEva ? MarkOwner.Eva : isWheelContact ? MarkOwner.Wheels : MarkOwner.Vehicle;

    // XML component identity, including third-party packs. No rover assembly reference.
    public static bool IsWheel(string component) => component == "OutOfOptionsWheel";

    // Persistent sites use Blasto's version 1 body-specific, decimetre-quantised pattern.
    public static int SiteSeed(string body, Point centre)
    {
        static uint Mix(uint hash, double coordinate)
        {
            ulong bits = BitConverter.DoubleToUInt64Bits(Math.Round(coordinate, 1));
            unchecked
            {
                hash = (hash ^ (uint)bits) * 16777619;
                return (hash ^ (uint)(bits >> 32)) * 16777619;
            }
        }

        uint hash = 2166136261;
        foreach (char c in body) hash = unchecked((hash ^ c) * 16777619);
        hash = Mix(Mix(Mix(hash, centre.X), centre.Y), centre.Z);
        return (int)(hash & 0x7fffffff);
    }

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
