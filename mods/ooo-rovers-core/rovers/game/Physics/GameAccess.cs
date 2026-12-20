using System.Reflection;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The one game member the adapter reaches without a public path: <c>ConstraintSim.ShapesVersion</c> (internal), which
/// tells when cached hull vertices may have gone stale. Resolved once at start; without it hulls are copied every step.
/// </summary>
internal static class GameAccess
{
    public const int NoVersion = int.MinValue;

    private static Func<int>? _shapesVersion;

    /// <summary>What could not be found, or null.</summary>
    public static string? Problem { get; private set; }

    public static bool HasShapesVersion => _shapesVersion != null;

    public static void Resolve()
    {
        Problem = null;
        MethodInfo? getter = typeof(ConstraintSim).GetProperty("ShapesVersion", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            ?.GetMethod;
        _shapesVersion = getter?.ReturnType == typeof(int) ? getter.CreateDelegate<Func<int>>() : null;
        if (_shapesVersion == null) Problem = "ConstraintSim.ShapesVersion not found: hull vertices are copied every step";
    }

    /// <summary>The game's shapes registry version, or <see cref="NoVersion"/> when unknown (then nothing may be cached).</summary>
    public static int ShapesVersion() => _shapesVersion?.Invoke() ?? NoVersion;
}
