using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.ExternalCrew;

namespace MeowSci.WingWalkerLib;

/// <summary>
/// Wing Walker's crew rendering: the shared open-seat drawing (shared/ExternalCrew) for its two mount templates, plus its
/// own standing posture (the model origin below the eye and the ground idle, through the shared hooks) and stats.
/// </summary>
public static partial class WingWalkerPatches
{
    private static bool _missingIdleLogged;

    public static bool IsApplied => ExternalCrewPatches.IsApplied;
    public static string? LastError => ExternalCrewPatches.LastError;

    public static void Apply(Harmony harmony)
    {
        if (IsApplied) return;
        ExternalCrewPatches.Apply(harmony, Hooks.Instance, h => ExternalCrewPatches.AddPatch(h,
            ExternalCrewPatches.Required(typeof(IVASeat), nameof(IVASeat.GetSeatedModelPointAsmb),
                typeof(float3).MakeByRefType(), typeof(double)),
            postfix: AccessTools.Method(typeof(WingWalkerPatches), nameof(AdjustStandingOrigin))));
        Console.WriteLine("wing-walker: helmeted external crew and immediate standing posture ready");
    }

    public static void Remove(Harmony harmony) => ExternalCrewPatches.Remove(harmony);

    private static void AdjustStandingOrigin(IVASeat __instance, in float3 __0, ref double3 __result)
    {
        if (!ExternalCrewParts.IsStanding(__instance)) return;
        // Keep PositionAsmb as the true eye for IVA cameras. Correct the model origin for
        // standing height, including native bone/portrait queries outside the draw callback.
        double3 forward = double3.Normalize(__instance.ForwardAxisAsmb);
        double3 right = double3.Cross(double3.Normalize(-__instance.UpAxisAsmb), forward).Normalized();
        double3 up = -double3.Cross(forward, right);
        __result -= up * (ExternalCrewParts.StandingEyeHeight + __0.Z);
    }

    private sealed partial class Hooks : ExternalCrewHooks
    {
        public static readonly Hooks Instance = new();

        public override string LogName => "wing-walker";

        public override bool IsOwnSeat(IVASeat seat) => ExternalCrewParts.IsExternal(seat);

        public override void Count(ExternalCrewEvent what)
        {
            switch (what)
            {
                case ExternalCrewEvent.FlightSeatSubmit: WingWalkerStats.Add(ref WingWalkerStats.FlightSeatSubmits); break;
                case ExternalCrewEvent.ProbeSeatSubmit: WingWalkerStats.Add(ref WingWalkerStats.ProbeSeatSubmits); break;
                case ExternalCrewEvent.ProbeFaceSkip: WingWalkerStats.Add(ref WingWalkerStats.ProbeFaceSkips); break;
                case ExternalCrewEvent.EditorSeatSubmit: WingWalkerStats.Add(ref WingWalkerStats.EditorSeatSubmits); break;
                case ExternalCrewEvent.Appearance: WingWalkerStats.Add(ref WingWalkerStats.ExternalAppearances); break;
                case ExternalCrewEvent.EditorCrewReleased: WingWalkerStats.Add(ref WingWalkerStats.EditorCrewReleased); break;
            }
        }

        public override void Reset()
        {
            StandingBodies.Clear();
            _missingIdleLogged = false;
        }
    }
}
