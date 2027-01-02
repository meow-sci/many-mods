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
    private const double DoorClosed = .45, RollStart = .53, VacuumStart = .72, VacuumEnd = .84;
    private const double SheetZ = -.91, SealedZ = -.567;
    private enum PoseState { Dirty, Vacant, Awake, Frozen }
    private PoseState lastPose;
    private Imprint lastPattern;
    private static (PartModel Near, PartModel Far)[]? imprints;
    private static readonly Dictionary<string, (PartModel Near, PartModel Far)> Pieces = new();
    private bool wantFar;
    internal bool Distant { get; private set; }
    internal static int AvatarCount => Avatars.Count;
    internal bool HasAvatar => avatar != null;
    internal bool RailLights { get; private set; }
    private const double HideSuit = .80;

    public static void LoadImprints()
    {
        static PartModel Model(string name) => PartModel.Get(
            (PartModelModule.Template)ModLibrary.Get<SubPartTemplate>("CNN_" + name + "_Visual").Components[0]);
        static (PartModel, PartModel) Pair(string id) => (Model(id), Model(id + "Far"));
        imprints = [Pair("Imprint"), Pair("Reach"), Pair("Brace"), Pair("Catnap"), Pair("Flip")];
        foreach (string id in new[] { "West", "East", "North", "South" }) Pieces[id] = Pair(id);
        foreach (string id in new[] { "Lights", "Roll", "Occupied", "Vacant" })
        {
            var model = Model(id);
            Pieces[id] = (model, model);
        }
        armMaterial = ModLibrary.Get<PbrMaterialReference>("CNN_Arm");
    }

    public static void UnloadImprints()
    {
        while (Avatars.Count > 0) Avatars[^1].ReleaseAvatar();
        armMaterial = null;
        Pieces.Clear();
        imprints = null;
    }

    private void Pose()
    {
        var t = Phase;
        bool occupied = Seat.AssignedKittenHash != KeyHash.Zero;
        var pose = Busy ? PoseState.Dirty : !occupied ? PoseState.Vacant :
            t == 1 ? PoseState.Frozen : PoseState.Awake;
        var pattern = t > VacuumStart ? Pattern : Imprint.Classic;
        bool distant = wantFar && pose == PoseState.Frozen;
        if (pose != PoseState.Dirty && lastPose == pose && lastPattern == pattern && Distant == distant) return;
        Distant = distant;
        bool changed = false;
        lastPose = pose;
        lastPattern = pattern;
        var door = Ease(t, 0, ReachStart) - Ease(t, Docked, DoorClosed);
        var rotation = doubleQuat.CreateFromAxisAngle(double3.UnitX, -OpenAngle * door);
        var roll = Ease(t, RollStart, VacuumStart);
        var vacuum = Ease(t, VacuumStart, VacuumEnd);
        var ice = Ease(t, VacuumEnd, 1);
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
            // KSA batches every attached PartModel, even at zero scale. Keep
            // its required slot with a tiny internal quad, sharing the dot batch.
            // The 2-triangle film, moving door and separate glass need no swap.
            if (dotModel != null && imprints != null && piece.Id is not ("Door" or "Pane" or "Film"))
            {
                var pair = piece.Id == "Imprint" ? imprints[(int)pattern] : Pieces[piece.Id];
                var desired = !visible ? dotModel : distant ? pair.Far : pair.Near;
                var module = piece.Modules.Get<PartModelModule>()[0];
                if (module.PartModel != desired)
                {
                    module.PartModel = desired;
                    changed = true;
                }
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
        if (changed) Parent.Tree!.RenderData.InvalidateMembership();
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
        static bool Prefix(LightModule __instance, in double4x4 matrixVehicleAsmb2Ego, IViewport viewport)
        {
            if (__instance.TemplateId is not ("CNN_Interior" or "CNN_InteriorFill")) return true;
            if (For(__instance.Parent.FullPart) is not { } tube) return true;
            if (__instance.Parent.Scale.X < .01)
            {
                if (viewport.IsMain()) tube.RailLights = false;
                return false;
            }
            var matrix = tube.Parent.MatrixAsmb2Ego(in matrixVehicleAsmb2Ego);
            var center = new double3(0, 0, -.8).Transform(matrix);
            var camera = viewport.GetCamera();
            double scale = tube.Parent.ScaleTotal.X;
            double w = camera.EgoToClip(center).W;
            double pixels = w <= 0 ? double.PositiveInfinity :
                .949 * Math.Abs(camera.MVP.projection.M22) * scale * viewport.Size.Y / w;
            bool far = UseDistant(pixels, tube.wantFar);
            bool show = !far && !camera.IsSphereOutsideFrustum(center, 2.5 * Math.Max(1, scale));
            // A secondary camera may need light, but cannot toggle the shared
            // mesh for the main view. Apply the main view's LOD at next build.
            if (viewport.IsMain())
            {
                tube.wantFar = far;
                tube.RailLights = show && __instance.IsActive;
            }
            return show;
        }
    }

    internal static bool UseDistant(double pixels, bool wasFar) => pixels < (wasFar ? 76 : 56);

    private static readonly List<Cryotube> Avatars = [];
    private KittenRenderable? avatar;
    private KeyHash drawn;
    private static readonly AccessTools.FieldRef<KittenRenderable, CharacterAvatar> Character =
        AccessTools.FieldRefAccess<KittenRenderable, CharacterAvatar>("_characterAvatar");
    private static readonly AccessTools.FieldRef<KittenRenderable, CatEarAnim> Ears =
        AccessTools.FieldRefAccess<KittenRenderable, CatEarAnim>("_catEarAnim");

    private void ReleaseAvatar()
    {
        if (avatar == null) return;
        Avatars.Remove(this);
        avatar.Dispose();
        avatar = null;
    }

    // The foil replaces the seated portrait model at the same point as the standing suit.
    [HarmonyPatch(typeof(IVASeat), nameof(IVASeat.UpdateSeatedRenderable))]
    private static class Passenger
    {
        static bool Prefix(IVASeat __instance, IViewport viewport, int inFrameIndex, double dt,
            in double4x4 matrixAsmb2Ego, bool inReceivesReflectionProbe)
        {
            if (For(__instance.Parent) is not { } tube) return true;
            if (viewport.Is(ViewportType.CharacterPortrait)) return !tube.ShowImprintPortrait;
            using var zone = Performance.Measure(Performance.Cpu.Passenger);
            double t = tube.Phase;
            if ((tube.Busy && t < Contact) || t >= HideSuit || tube.Occupant is not { } kitten)
            {
                tube.ReleaseAvatar();
                return false;
            }
            if (tube.drawn != kitten.NameHash) tube.ReleaseAvatar();
            tube.drawn = kitten.NameHash;
            if (tube.avatar == null)
            {
                tube.avatar = new KittenRenderable(kitten.Character);
                Avatars.Add(tube);
            }
            var model = tube.avatar;
            var character = Character(model);
            character.Attachments.Mmu.Enabled = tube.Busy && t < .30;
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
            var locomotion = tube.Waking && t < .28
                ? new LocomotionState { Mode = LocomotionMode.Mmu }
                : new LocomotionState { Mode = LocomotionMode.Grounded, UprightAlignment = 1 };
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
