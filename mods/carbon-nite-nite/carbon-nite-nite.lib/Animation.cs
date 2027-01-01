using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    private static double Ease(double time, double start, double end)
    {
        var t = Math.Clamp((time - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static readonly double3 Hinge = new(0, -.53, -.977);
    // Side limit is 90° + atan(Flare) ≈ 123°. Swing another 32° clear of the approach.
    private const double OpenAngle = 155 * Math.PI / 180;
    // Recess the sealed sheet behind the four light strips. Its highest point
    // projects 223 mm toward the glass, leaving 189 mm clear at full draw.
    private const double SheetZ = -.91, SealedZ = -.567;
    private enum PoseState { Dirty, Vacant, Awake, Frozen }
    private PoseState lastPose;
    private Imprint lastPattern;
    private static PartModel[]? imprints;

    public static void LoadImprints()
    {
        static PartModel Model(string id) => PartModel.Get(
            (PartModelModule.Template)ModLibrary.Get<SubPartTemplate>(id).Components[0]);
        imprints = [Model("CNN_Imprint_Visual"), Model("CNN_Reach_Visual"), Model("CNN_Brace_Visual"),
            Model("CNN_Catnap_Visual"), Model("CNN_Flip_Visual")];
    }

    public static void UnloadImprints() => imprints = null;

    private void Pose()
    {
        var t = Phase;
        bool occupied = Seat.AssignedKittenHash != KeyHash.Zero;
        var pose = Busy ? PoseState.Dirty : !occupied ? PoseState.Vacant :
            t == 1 ? PoseState.Frozen : PoseState.Awake;
        var pattern = t > .72 ? Pattern : Imprint.Classic;
        if (pose != PoseState.Dirty && lastPose == pose && lastPattern == pattern) return;
        lastPose = pose;
        lastPattern = pattern;
        var door = Ease(t, 0, ReachStart) - Ease(t, Docked, .45);
        var rotation = doubleQuat.CreateFromAxisAngle(double3.UnitX, -OpenAngle * door);
        var roll = Ease(t, .53, .72);
        var vacuum = Ease(t, .72, .84);
        var ice = Ease(t, .84, 1);
        var filmDepth = SheetZ + (SealedZ - SheetZ) * vacuum;
        foreach (var piece in Parent.SubParts)
        {
            var position = double3.Zero;
            var orientation = doubleQuat.Identity;
            var size = double3.One;
            bool visible = true;
            switch (piece.Id)
            {
                case "Door" or "Pane":
                    position = Hinge - Hinge.Transform(rotation);
                    orientation = rotation;
                    break;
                case "Vacant": visible = !occupied; break;
                case "Occupied": visible = occupied; break;
                case "Lights": visible = (occupied || Busy) && (!Busy || t > .025); break;
                case "Film":
                    visible = roll > .001 && vacuum == 0;
                    size.X = roll;
                    position = new(.75 * (1 - roll), 0, filmDepth);
                    break;
                case "Roll":
                    visible = roll > 0 && roll < 1;
                    position = new(.75 - 1.50 * roll, 0, filmDepth);
                    orientation = doubleQuat.CreateFromAxisAngle(double3.UnitY, 64 * roll);
                    break;
                case "Imprint":
                    visible = vacuum > 0;
                    // Switch only this part's instance before KSA builds its batches.
                    // The shared XML template and other tubes stay untouched.
                    if (visible && imprints != null)
                    {
                        var module = piece.Modules.Get<PartModelModule>()[0];
                        var model = imprints[(int)pattern];
                        if (module.PartModel != model)
                        {
                            module.PartModel = model;
                            Parent.Tree!.RenderData.InvalidateMembership();
                        }
                    }
                    size.Z = Math.Max(.001, vacuum);
                    position.Z = filmDepth;
                    break;
                case "West" or "East":
                    visible = ice > .001;
                    size.Y = ice;
                    position.Y = (piece.Id == "West" ? -.487 : .487) * (1 - ice);
                    break;
                case "North" or "South":
                    visible = ice > .001;
                    size.X = ice;
                    position.X = (piece.Id == "South" ? -.764 : .764) * (1 - ice);
                    break;
                default: continue;
            }
            if (!visible)
            {
                size = new double3(.001);
                position = new(0, 0, -.06);
            }
            if (piece.Scale != size) piece.Scale = size;
            if (piece.PositionParentAsmb != position) piece.PositionParentAsmb = position;
            if (piece.Asmb2ParentAsmb != orientation) piece.Asmb2ParentAsmb = orientation;
        }
    }

    [HarmonyPatch(typeof(PartTreeRenderData), nameof(PartTreeRenderData.EnsureBuilt))]
    private static class Articulation
    {
        static void Prefix(PartTree inTree, ulong inFrameCount, ulong ____builtFrame)
        {
            if (inFrameCount == ____builtFrame || !TryGetFrom(inTree.States, out var list)) return;
            using var zone = Performance.Measure(Performance.Cpu.Pose);
            foreach (var tube in list.Modules) tube.Pose();
        }
    }

    [HarmonyPatch(typeof(LightModule), nameof(LightModule.UpdateRenderData))]
    private static class Interior
    {
        static bool Prefix(LightModule __instance) =>
            __instance.TemplateId is not ("CNN_Interior" or "CNN_InteriorFill") || __instance.Parent.Scale.X > .01;
    }

    private KittenRenderable? avatar;
    private KeyHash drawn;
    private static readonly AccessTools.FieldRef<KittenRenderable, CharacterAvatar> Character =
        AccessTools.FieldRefAccess<KittenRenderable, CharacterAvatar>("_characterAvatar");
    private static readonly AccessTools.FieldRef<KittenRenderable, CatEarAnim> Ears =
        AccessTools.FieldRefAccess<KittenRenderable, CatEarAnim>("_catEarAnim");

    private void ReleaseAvatar()
    {
        avatar?.Dispose();
        avatar = null;
    }

    // A separate standing renderable leaves KSA's portrait and physical crew slot intact.
    [HarmonyPatch(typeof(IVASeat), nameof(IVASeat.UpdateSeatedRenderable))]
    private static class Passenger
    {
        static bool Prefix(IVASeat __instance, IViewport viewport, int inFrameIndex, double dt,
            in double4x4 matrixAsmb2Ego, bool inReceivesReflectionProbe)
        {
            if (For(__instance.Parent) is not { } tube || viewport.Is(ViewportType.CharacterPortrait)) return true;
            using var zone = Performance.Measure(Performance.Cpu.Passenger);
            double t = tube.Phase;
            if ((tube.Busy && t < .14) || t >= .80 || tube.Occupant is not { } kitten)
            {
                tube.ReleaseAvatar();
                return false;
            }
            if (tube.drawn != kitten.NameHash) tube.ReleaseAvatar();
            tube.drawn = kitten.NameHash;
            var model = tube.avatar ??= new KittenRenderable(kitten.Character);
            var character = Character(model);
            character.Attachments.Mmu.Enabled = tube.Busy && !tube.Waking && t < .30;
            // Let the collar retract the visor and helmet together. Transform
            // copies are local to this draw, so multiple views cannot accumulate scale.
            ref var helmet = ref character.Attachments.Helmet;
            var shell = helmet.HelmetTransform;
            var visor = helmet.VisorTransform;
            float extension = 1 - (float)Ease(t, .46, .525);
            helmet.Enabled = extension > .01f;
            Ears(model).ExpressionWeight = extension;
            model.ReceivesReflectionProbe = inReceivesReflectionProbe;
            model.ConditionRung = KittenRenderable.ReadConditionRung(kitten);
            var waist = tube.Waist(t, out var rotation);
            var pose = double4x4.CreateFromQuaternion(rotation)
                * double4x4.CreateTranslation(waist - Grip.Transform(rotation))
                * tube.Parent.MatrixAsmb2Ego(in matrixAsmb2Ego);
            var locomotion = new LocomotionState { Mode = LocomotionMode.Grounded, UprightAlignment = 1 };
            KittenAnimInputs inputs = default;
            var fright = t > .49 ? new double3(.001, 0, 0) : double3.Zero;
            var fold = float4x4.CreateScale(extension);
            helmet.HelmetTransform = shell * fold;
            helmet.VisorTransform = visor * fold;
            try
            {
                model.UpdateRenderData(viewport, inFrameIndex, dt, float4x4.Pack(in pose),
                    fright, fright, in locomotion, in inputs);
            }
            finally
            {
                helmet.HelmetTransform = shell;
                helmet.VisorTransform = visor;
            }
            return false;
        }
    }
}
