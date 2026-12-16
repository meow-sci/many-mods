using System;
using System.Runtime.CompilerServices;
using KSA;
using MeowSci.ExternalCrew;

namespace MeowSci.WingWalkerLib;

public static partial class WingWalkerPatches
{
    private sealed record StandingBody(AnimatedRenderable Model, AnimationAssetRef Clip);
    private static readonly ConditionalWeakTable<KittenRenderable, StandingBody> StandingBodies = new();

    private sealed partial class Hooks
    {
        // The shared draw has put on the helmet and ears; a Standing Mount also swaps the seated idle for the ground idle.
        public override void BeginAppearance(IVASeat seat, KittenRenderable kitten, AnimatedRenderable model,
            ref AnimationAssetRef? seatedIdle, AnimationAssetRef? groundIdle, ref ExternalCrewPose pose)
        {
            if (!ExternalCrewParts.IsStanding(seat)) return;
            if (groundIdle == null)
            {
                if (_missingIdleLogged) return;
                _missingIdleLogged = true;
                Console.WriteLine("wing-walker: character has no standing idle; retaining its native seated animation");
                return;
            }
            // Recorded before anything changes, so the shared finalizer undoes it also after a throw.
            pose = new ExternalCrewPose { Changed = true, Model = model, SeatedClip = seatedIdle, Frozen = model.FreezeAnimation };
            WingWalkerStats.Add(ref WingWalkerStats.StandingAppearances);
            seatedIdle = null;
            model.FreezeAnimation = false;
            if (!StandingBodies.TryGetValue(kitten, out StandingBody? initialized)
                || !ReferenceEquals(initialized.Model, model) || !ReferenceEquals(initialized.Clip, groundIdle))
            {
                // A timed crossfade from the constructor's seated pose never finishes at dt=0.
                // Restart once with zero blend; later views/frames retain the native idle clock.
                model.PlayAnimation(groundIdle, 0f);
                WingWalkerStats.Add(ref WingWalkerStats.StandingPoseStarts);
                StandingBodies.Remove(kitten);
                StandingBodies.Add(kitten, new StandingBody(model, groundIdle));
            }
            else model.SetAnimation(groundIdle, 0f);
        }

        public override void FinishAppearance(ref AnimationAssetRef? seatedIdle, in ExternalCrewPose pose)
        {
            seatedIdle = pose.SeatedClip;
            if (pose.Model != null) pose.Model.FreezeAnimation = pose.Frozen;
        }
    }
}
