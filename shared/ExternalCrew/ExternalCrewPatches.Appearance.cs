using KSA;

namespace MeowSci.ExternalCrew;

internal static partial class ExternalCrewPatches
{
    private struct AppearanceState
    {
        public CharacterAvatar? Avatar;
        public CatEarAnim? Ear;
        public CatConditionAnim? Condition;
        public StaticMeshRenderable? HelmetMesh, VisorMesh;
        public bool HelmetEnabled, HelmetVisible, VisorVisible, PoseEars;
        public float EarWeight;
        // Filled by the consumer's hook before it changes anything, so a throw midway is still undone.
        public ExternalCrewPose Pose;
    }

    // The native seat has created its renderable by this public call. Holding the override
    // across the entire render also covers selectors that the JIT has inlined into this body.
    private static void BeginExternalAppearance(KittenRenderable __instance,
        CharacterAvatar ____characterAvatar, CatEarAnim ____catEarAnim, CatConditionAnim ____catConditionAnim,
        ref AnimationAssetRef? ____seatedIdleAnim, AnimationAssetRef? ____groundIdleAnim,
        out AppearanceState __state)
    {
        __state = default;
        IVASeat? seat = _externalSeat;
        if (seat == null || !ReferenceEquals(seat.Renderable, __instance)) return;

        CharacterAvatar avatar = ____characterAvatar;
        AnimatedRenderable model = avatar.Core.CharacterModel;
        StaticMeshRenderable? helmet = avatar.Attachments.Helmet.HelmetMesh;
        StaticMeshRenderable? visor = avatar.Attachments.Helmet.VisorMesh;
        __state = new AppearanceState
        {
            Avatar = avatar, Ear = ____catEarAnim, Condition = ____catConditionAnim, HelmetMesh = helmet, VisorMesh = visor,
            HelmetEnabled = avatar.Attachments.Helmet.Enabled, HelmetVisible = helmet?.Visible ?? false,
            VisorVisible = visor?.Visible ?? false, EarWeight = ____catEarAnim.ExpressionWeight,
            PoseEars = ____catConditionAnim.PoseEars,
        };

        Count(ExternalCrewEvent.Appearance);
        // Keep helmet-compatible ears in every viewport: native body poses are cached per frame.
        // Mesh visibility hides the own-seat helmet in first person without changing that pose.
        avatar.Attachments.Helmet.Enabled = true;
        ____catEarAnim.ExpressionWeight = 1f;
        if (helmet != null) helmet.Visible = helmet.Visible && !__instance.HideHead;
        if (visor != null) visor.Visible = visor.Visible && !__instance.HideHead;
        // The native seat continues to own the avatar and its disabled MMU/backpack.

        _hooks?.BeginAppearance(seat, __instance, model, ref ____seatedIdleAnim, ____groundIdleAnim, ref __state.Pose);
    }

    private static void FinishExternalAppearance(ref AnimationAssetRef? ____seatedIdleAnim, AppearanceState __state)
    {
        if (__state.Avatar is not CharacterAvatar avatar) return;
        if (__state.Pose.Changed) _hooks?.FinishAppearance(ref ____seatedIdleAnim, in __state.Pose);
        avatar.Attachments.Helmet.Enabled = __state.HelmetEnabled;
        if (__state.HelmetMesh != null) __state.HelmetMesh.Visible = __state.HelmetVisible;
        if (__state.VisorMesh != null) __state.VisorMesh.Visible = __state.VisorVisible;
        if (__state.Ear != null) __state.Ear.ExpressionWeight = __state.EarWeight;
        if (__state.Condition != null) __state.Condition.PoseEars = __state.PoseEars;
    }
}
