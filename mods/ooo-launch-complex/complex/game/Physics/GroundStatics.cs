using System;
using System.Reflection;
using System.Reflection.Emit;
using BepuPhysics;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;

/// <summary>
/// Makes our statics count as ground for the game's own contact code without patching it (docs/complex/integration.md,
/// "Collision"): each is listed among the bubble's ground clutter statics (<c>BubbleClutterStatics._statics</c>) with an
/// infinite mass. The stock contact filter (<c>NarrowPhaseCallbacks.AllowContactGeneration</c>) then admits it, the
/// ground test (<c>ConstraintSim.IsGroundSurfaceFor</c>) answers yes for every body, so kittens stand, walk and get
/// traction and craft land and come to rest, and no hit can ever reach the energy that displaces or destroys a piece of
/// clutter (mass times energy per kilogram is infinite).
/// <para>Why not postfixes on those two methods: both are small and marked AggressiveInlining, and the JIT copies them
/// into the narrow phase when it recompiles it at full optimisation, after which a postfix no longer runs. Measured in
/// game: a kitten stood on a floor of ours for about four seconds and then fell through it; the postfix counters stopped
/// at the same moment.</para>
/// <para>What else follows from being listed as clutter: stock part-load recording skips clutter statics, so a crash into
/// a building does not load parts the way terrain does; parachute cloth and the clutter queries treat the buildings as
/// clutter shapes. The bubble clears the list when it is reset; the sync lists ours again at its next pass.</para>
/// Built once; the delegates are IL against the private field and struct, checked at install.
/// </summary>
internal static class GroundStatics
{
    private static Action<BubbleClutterStatics, StaticHandle>? _add;
    private static Action<BubbleClutterStatics, StaticHandle>? _remove;

    /// <summary>Builds the delegates; throws when the game no longer has the field, struct or constructor.</summary>
    public static void Install()
    {
        var field = typeof(BubbleClutterStatics).GetField("_statics", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException("BubbleClutterStatics._statics is gone");
        var info = typeof(BubbleClutterStatics).GetNestedType("ClutterStaticInfo", BindingFlags.NonPublic)
            ?? throw new MissingMemberException("BubbleClutterStatics.ClutterStaticInfo is gone");
        var key = typeof(BubbleClutterStatics.ClutterInstanceKey);
        var ctor = info.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [key, typeof(float)])
            ?? throw new MissingMethodException("ClutterStaticInfo(ClutterInstanceKey, float) is gone");
        var dictionary = field.FieldType;
        if (!dictionary.IsGenericType || dictionary.GetGenericArguments()[0] != typeof(StaticHandle) || dictionary.GetGenericArguments()[1] != info)
            throw new MissingFieldException("BubbleClutterStatics._statics is no longer a Dictionary<StaticHandle, ClutterStaticInfo>");
        var setItem = dictionary.GetMethod("set_Item") ?? throw new MissingMethodException("Dictionary.set_Item");
        var remove = dictionary.GetMethod("Remove", [typeof(StaticHandle)]) ?? throw new MissingMethodException("Dictionary.Remove");

        var add = new DynamicMethod("PreGameGroundStaticsAdd", null, [typeof(BubbleClutterStatics), typeof(StaticHandle)],
            typeof(BubbleClutterStatics), skipVisibility: true);
        var il = add.GetILGenerator();
        var keyLocal = il.DeclareLocal(key);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldloca_S, keyLocal);
        il.Emit(OpCodes.Initobj, key);
        il.Emit(OpCodes.Ldloc, keyLocal);
        il.Emit(OpCodes.Ldc_R4, float.PositiveInfinity);
        il.Emit(OpCodes.Newobj, ctor);
        il.Emit(OpCodes.Callvirt, setItem);
        il.Emit(OpCodes.Ret);
        _add = add.CreateDelegate<Action<BubbleClutterStatics, StaticHandle>>();

        var take = new DynamicMethod("PreGameGroundStaticsRemove", null, [typeof(BubbleClutterStatics), typeof(StaticHandle)],
            typeof(BubbleClutterStatics), skipVisibility: true);
        il = take.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Callvirt, remove);
        il.Emit(OpCodes.Pop);
        il.Emit(OpCodes.Ret);
        _remove = take.CreateDelegate<Action<BubbleClutterStatics, StaticHandle>>();
    }

    /// <summary>Lists a static of ours as ground in its simulation's bubble; false when the simulation has no bubble clutter.</summary>
    public static bool Add(ConstraintSim sim, StaticHandle handle)
    {
        var clutter = sim.ClutterStatics;
        if (clutter == null || _add == null) return false;
        if (!clutter.IsClutterStatic(handle)) _add(clutter, handle);
        return true;
    }

    /// <summary>Takes a static of ours off the list, before it leaves the simulation.</summary>
    public static void Remove(ConstraintSim sim, StaticHandle handle)
    {
        var clutter = sim.ClutterStatics;
        if (clutter != null && _remove != null) _remove(clutter, handle);
    }
}
