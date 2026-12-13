using System.Reflection;
using BepuPhysics;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;
using BepuPhysics.Constraints.Contact;
using KSA;

namespace Purr2D2.Slicing;

/// <summary>
/// Cut pieces are usually the first convex hulls of a session, and .NET compiled the physics code for a hull against
/// every other shape, and for new contacts between two bodies, in the frame in which they appeared. These are the
/// methods to compile beforehand. Nothing of them is called here.
/// </summary>
internal static class HullCollisionMethods
{
    private const BindingFlags Any = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Static | BindingFlags.Instance;

    internal static IEnumerable<MethodBase> Roots()
    {
        var game = typeof(Vehicle).Assembly.GetType("KSA.NarrowPhaseCallbacks", true)!;
        Type Nested(string name) => (typeof(NarrowPhase<>).GetNestedType(name, Any)
            ?? throw new MissingMemberException("NarrowPhase." + name)).MakeGenericType(game);
        var callbacks = Nested("CollisionCallbacks");
        var registry = DefaultTypes.CreateDefaultCollisionTaskRegistry();
        var tasks = (CollisionTask[])(typeof(CollisionTaskRegistry).GetField("tasks", Any)
            ?? throw new MissingFieldException("Bepu's collision tasks are unavailable.")).GetValue(registry)!;
        foreach (var type in tasks.Where(t => t != null).Select(t => t.GetType()))
        {
            if (!type.GetGenericArguments().Contains(typeof(BepuPhysics.Collidables.ConvexHull))) continue;
            yield return type.GetMethod("ExecuteBatch", Any)!.MakeGenericMethod(callbacks);
            // The testers have one body for each combination of orientations.
            foreach (var tester in type.GetGenericArguments().Where(a => a.Name.EndsWith("Tester", StringComparison.Ordinal)))
                foreach (var test in tester.GetMethods(Any).Where(m => m.Name == "Test")) yield return test;
        }
        var add = Nested("PendingConstraintAddCache").GetMethod("AddToSimulationSpeculative", Any)
            ?? throw new MissingMethodException("Bepu's contact creation is unavailable.");
        foreach (var (contact, impulses) in new[]
        {
            (typeof(Contact1), typeof(ContactImpulses1)), (typeof(Contact2), typeof(ContactImpulses2)),
            (typeof(Contact3), typeof(ContactImpulses3)), (typeof(Contact4), typeof(ContactImpulses4)),
            (typeof(Contact2Nonconvex), typeof(ContactImpulses2)), (typeof(Contact3Nonconvex), typeof(ContactImpulses3)),
            (typeof(Contact4Nonconvex), typeof(ContactImpulses4)),
        }) yield return add.MakeGenericMethod(typeof(TwoBodyHandles), contact, impulses);
    }

    internal static bool Include(MethodBase method) => method.DeclaringType?.Namespace is { } name
        && (name.StartsWith("BepuPhysics", StringComparison.Ordinal) || name.StartsWith("BepuUtilities", StringComparison.Ordinal));
}
