using System;
using System.Collections.Generic;
using System.Reflection;
using Brutal.GlfwApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.ExternalCrew;

/// <summary>
/// Native crew in seats that are open to space (README.md): drawn on vessels the player does not control and in the
/// editor's part trees, with helmet and helmet ears, the head hidden in the own view, and released in the editor when the
/// seat is picked up or copied. Which seats are open is the consumer's <see cref="ExternalCrewHooks.IsOwnSeat"/>. Each
/// consumer compiles its own copy (internal types), so two consumers have separate state and patches.
/// </summary>
internal static partial class ExternalCrewPatches
{
    private static readonly List<(MethodBase Target, MethodInfo Patch)> Patches = new();
    private static bool _renderErrorLogged;
    [ThreadStatic] private static IVASeat? _externalSeat;
    private static ExternalCrewHooks? _hooks;

    public static bool IsApplied { get; private set; }
    public static string? LastError { get; private set; }

    /// <summary>
    /// Puts the patches in for <paramref name="hooks"/>' seats. <paramref name="more"/> may add the consumer's own patches
    /// through <see cref="AddPatch"/>, so a failure takes them out too. A second call while applied does nothing. Throws
    /// (after taking every patch out again) when the game no longer has what the patches need.
    /// </summary>
    public static void Apply(Harmony harmony, ExternalCrewHooks hooks, Action<Harmony>? more = null)
    {
        if (IsApplied) return;
        LastError = null;
        _hooks = hooks;
        try
        {
            RequireField("_seatedIdleAnim", typeof(AnimationAssetRef));
            RequireField("_groundIdleAnim", typeof(AnimationAssetRef));
            RequireField("_characterAvatar", typeof(CharacterAvatar));
            RequireField("_catEarAnim", typeof(CatEarAnim));
            RequireField("_catConditionAnim", typeof(CatConditionAnim));
            Add(harmony, Required(typeof(SuperMeshRenderSystem), nameof(SuperMeshRenderSystem.ClearBuckets), typeof(IViewport)),
                postfix: nameof(AfterClearBuckets));
            Add(harmony, Required(typeof(KittenRenderable), nameof(KittenRenderable.UpdateRenderData),
                    typeof(IViewport), typeof(int), typeof(double), typeof(float4x4), typeof(double3), typeof(double3),
                    typeof(LocomotionState).MakeByRefType(), typeof(KittenAnimInputs).MakeByRefType()),
                prefix: nameof(BeginExternalAppearance), finalizer: nameof(FinishExternalAppearance));
            // KSA 6016 appended bool inReceivesReflectionProbe; this exact array must list it.
            Add(harmony, Required(typeof(IVASeat), nameof(IVASeat.UpdateSeatedRenderable),
                    typeof(IViewport), typeof(int), typeof(double), typeof(double4x4).MakeByRefType(), typeof(bool)),
                prefix: nameof(BeginSeat), finalizer: nameof(FinishSeat));
            // No boarding patch: since KSA 6023 KittenEva.BoardVehicle seats the kitten in the exact
            // aligned IVASeat (Vehicle.AddCrew(KeyHash, IVASeat)).
            Add(harmony, Required(typeof(VehicleEditor), nameof(VehicleEditor.OnMouseButton),
                    typeof(GlfwWindow), typeof(GlfwMouseButton), typeof(GlfwButtonAction), typeof(GlfwModifier)),
                prefix: nameof(BeginEditorInteraction), postfix: nameof(FinishEditorInteraction));
            Add(harmony, Required(typeof(PartCloner), "Gather", typeof(Part), typeof(uint)),
                prefix: nameof(BeforeEditorClone));
            more?.Invoke(harmony);
            IsApplied = true;
        }
        catch (Exception ex)
        {
            Remove(harmony);
            LastError = ex.Message;
            throw;
        }
    }

    /// <summary>Takes every patch of this copy out again (also the consumer's own added through <see cref="AddPatch"/>).</summary>
    public static void Remove(Harmony harmony)
    {
        IsApplied = false;
        for (int i = Patches.Count - 1; i >= 0; i--)
            harmony.Unpatch(Patches[i].Target, Patches[i].Patch);
        Patches.Clear();
        _externalSeat = null;
        _hooks?.Reset();
        _hooks = null;
        _renderErrorLogged = false;
        LastError = null;
    }

    /// <summary>A game method, or <see cref="MissingMethodException"/> when the game no longer has it.</summary>
    public static MethodInfo Required(Type type, string name, params Type[] args) =>
        AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.FullName, name);

    /// <summary>A consumer's own patch, recorded before it goes in so <see cref="Remove"/> also takes it out.</summary>
    public static void AddPatch(Harmony harmony, MethodBase target, MethodInfo? prefix = null, MethodInfo? postfix = null,
        MethodInfo? finalizer = null)
    {
        // Record before installation so rollback also handles a partially installed patch set.
        foreach (MethodInfo? patch in new[] { prefix, postfix, finalizer })
            if (patch != null) Patches.Add((target, patch));
        harmony.Patch(target, prefix: Wrap(prefix), postfix: Wrap(postfix), finalizer: Wrap(finalizer));
    }

    private static void RequireField(string name, Type fieldType)
    {
        FieldInfo field = AccessTools.Field(typeof(KittenRenderable), name)
            ?? throw new MissingFieldException(typeof(KittenRenderable).FullName, name);
        if (field.FieldType != fieldType)
            throw new InvalidOperationException($"KittenRenderable.{name} has an unsupported type.");
    }

    private static void Add(Harmony harmony, MethodInfo target, string? prefix = null,
        string? postfix = null, string? finalizer = null) =>
        AddPatch(harmony, target, Find(prefix), Find(postfix), Find(finalizer));

    private static MethodInfo? Find(string? name) => name == null ? null
        : AccessTools.Method(typeof(ExternalCrewPatches), name)
            ?? throw new MissingMethodException(typeof(ExternalCrewPatches).FullName, name);
    private static HarmonyMethod? Wrap(MethodInfo? method) => method == null ? null : new HarmonyMethod(method);

    private static bool IsOwn(IVASeat seat) => _hooks is { } hooks && hooks.IsOwnSeat(seat);

    private static void Count(ExternalCrewEvent what) => _hooks?.Count(what);

    private static void BeginSeat(IVASeat __instance, out IVASeat? __state)
    {
        __state = _externalSeat;
        _externalSeat = IsOwn(__instance) ? __instance : null;
    }

    private static void FinishSeat(IVASeat? __state) => _externalSeat = __state;
}
