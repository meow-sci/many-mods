#if RECOVERY_TEST
using System.Numerics;
using System.Text.Json;
using BepuPhysics.CollisionDetection;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class NativeManifoldGuard
{
    [AgentCommand("rover.manifoldTest", Summary = "Test the contact guard with isolated malformed manifolds and mixed good and bad points.")]
    internal static string Test(string parameters)
    {
        int manifolds = RejectedManifolds, contacts = RejectedContacts;
        var convex = new ConvexContactManifold
        {
            Count = 2, Normal = Vector3.UnitY,
            Contact0 = new() { Depth = float.NaN },
            Contact1 = new() { Depth = -0.25f, FeatureId = 17, Offset = Vector3.UnitZ }
        };
        bool keptConvex = BeforeConvex(default, ref convex) && convex.Count == 1 && convex.Normal == Vector3.UnitY
            && convex.Contact0.Depth == -0.25f && convex.Contact0.FeatureId == 17 && convex.Contact0.Offset == Vector3.UnitZ;
        convex.Normal = new Vector3(float.NaN);
        bool rejectedNormal = !BeforeConvex(default, ref convex) && convex.Count == 0;
        var nonconvex = new NonconvexContactManifold
        {
            Count = 4,
            Contact0 = new() { Normal = Vector3.UnitY, Offset = new Vector3(float.PositiveInfinity) },
            Contact1 = new() { Normal = Vector3.UnitX, Depth = 1, FeatureId = 31 },
            Contact2 = new() { Normal = new Vector3(float.NaN) },
            Contact3 = new() { Normal = Vector3.UnitZ, Depth = 2, FeatureId = 53 }
        };
        bool keptNonconvex = BeforeNonconvex(default, ref nonconvex) && nonconvex.Count == 2
            && nonconvex.Contact0.FeatureId == 31 && nonconvex.Contact0.Normal == Vector3.UnitX && nonconvex.Contact0.Depth == 1
            && nonconvex.Contact1.FeatureId == 53 && nonconvex.Contact1.Normal == Vector3.UnitZ && nonconvex.Contact1.Depth == 2;
        nonconvex.OffsetB = new Vector3(float.NaN);
        bool rejectedOffset = !BeforeNonconvex(default, ref nonconvex) && nonconvex.Count == 0;
        return JsonSerializer.Serialize(new
        {
            installed = Installed, keptConvex, keptNonconvex, rejectedNormal, rejectedOffset,
            rejectedManifolds = RejectedManifolds - manifolds, rejectedContacts = RejectedContacts - contacts
        });
    }
}
#endif
