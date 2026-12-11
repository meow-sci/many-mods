using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// One logo stuck on a vessel: what the player chose (stored) plus what this frame resolved (runtime).
/// The anchor lives in a (sub-)part's local frame, so it rides the vessel through flight, floating-origin
/// shifts and vessel switches with nothing recomputed but the final matrix. Game thread only.
/// </summary>
internal sealed class PlacedLogo
{
    private static int _nextId = 1;

    public int Id { get; } = _nextId++;

    // ---- stored --------------------------------------------------------------------------------

    public string Brand = "";
    public string LogoFile = "";

    /// <summary>Absolute path of the image (the texture cache key); not stored, found from the brand and file name.</summary>
    public string ImagePath = "";

    public string VehicleId = "";

    /// <summary>Tree-child indices from the vessel's root, then sub-part indices: the save-stable address.</summary>
    public int[] TreePath = Array.Empty<int>();
    public int[] SubPartPath = Array.Empty<int>();

    /// <summary>The part's template id when placed; a different part at the same address leaves the logo dormant.</summary>
    public string PartTemplateId = "";

    /// <summary>Part-local metres.</summary>
    public double3 Position;

    /// <summary>Part-local surface normal at placement.</summary>
    public double3 Normal;

    /// <summary>Part-local direction the image's top faces before <see cref="RollDeg"/>.</summary>
    public double3 Up;

    public double RollDeg;
    public bool FlipX;
    public bool FlipY;
    public double Width = 1;
    public double Height = 1;
    public double Depth = 0.5;

    /// <summary>
    /// Laid round the hull's curve instead of projected flat: round the line through <see cref="WrapCentre"/> along
    /// <see cref="WrapAxis"/>, both in the anchor part's frame like <see cref="Position"/>.
    /// </summary>
    public bool Wrapped;
    public double3 WrapCentre;
    public double3 WrapAxis;
    public double Alpha = 1;

    /// <summary>Placed by "Auto apply brand" (so re-branding replaces only these).</summary>
    public bool Auto;

    // ---- runtime -------------------------------------------------------------------------------

    /// <summary>The part's runtime id (changes on every load; <see cref="TreePath"/> does not).</summary>
    public uint PartInstanceId;

    public Vehicle? Vehicle;
    public Part? Part;

    /// <summary>
    /// Non-zero for a logo on the vehicle editor's craft: the editor's own id of the (full) part it sits on, which
    /// survives undo and redo rebuilding the parts; <see cref="SubPartPath"/> then leads from that part, and
    /// <see cref="VehicleId"/> is <see cref="BrandingLayer.EditorTargetId"/>. Never saved: a design's logos are
    /// saved with the design.
    /// </summary>
    public int EditorPartId;

    /// <summary>
    /// Runtime, in the editor: a checksum of its part's shape (the part's scale and every sub-part's place, turn
    /// and scale within it) when the logo was first seen there; NaN until then. A different checksum later means
    /// the part was rescaled or rearranged under the logo, which removes it.
    /// </summary>
    public double EditorShape = double.NaN;

    public bool InEditor => EditorPartId != 0;
    public int TextureHandle = -1;
    public DecalImageState ImageState = DecalImageState.Missing;

    /// <summary>The part of the image drawn (an animation's current frame); zero size = the whole image.</summary>
    public float4 FrameRect { get; set; }

    /// <summary>Whether an animated image (a GIF of several frames) plays; when not, it shows its first frame.</summary>
    public bool Animate = true;

    /// <summary>How fast it plays: 1 = as the file says.</summary>
    public double AnimationSpeed = 1.0;

    public const double MinAnimationSpeed = 0.1;
    public const double MaxAnimationSpeed = 4.0;

    /// <summary>A speed within <see cref="MinAnimationSpeed"/> to <see cref="MaxAnimationSpeed"/> (1 when not a number).</summary>
    public static double ClampSpeed(double speed)
        => double.IsFinite(speed) ? Math.Clamp(speed, MinAnimationSpeed, MaxAnimationSpeed) : 1.0;

    /// <summary>The image's frame layout once it is on the GPU; null for a still image (or not loaded yet).</summary>
    public DecalAtlas? Atlas;

    /// <summary>
    /// Runtime: animation settings being tried in the Vessel tab, shown in place of <see cref="Animate"/> and
    /// <see cref="AnimationSpeed"/> until frame <see cref="PreviewUntilFrame"/> (the tab renews it each frame it is
    /// open, so closing it drops the preview). Never saved: Confirm copies them over.
    /// </summary>
    public bool PreviewAnimate;
    public double PreviewSpeed = 1.0;
    public int PreviewUntilFrame = -1;

    /// <summary>Sets <see cref="FrameRect"/> to the frame showing at <paramref name="clockMs"/>. Allocation-free.</summary>
    public void UpdateFrame(double clockMs, int frame)
    {
        var previewing = frame <= PreviewUntilFrame;
        FrameIndex = FrameIndexOf(Atlas, previewing ? PreviewAnimate : Animate,
            previewing ? PreviewSpeed : AnimationSpeed, clockMs);
        FrameRect = RectOf(Atlas, FrameIndex);
    }

    /// <summary>The animation frame drawn this frame (0 for a still image).</summary>
    public int FrameIndex;

    /// <summary>True for an image of more than one frame (known once it is loaded).</summary>
    public bool IsAnimated => Atlas is { IsAnimated: true };

    /// <summary>The frame of <paramref name="atlas"/> to draw at <paramref name="clockMs"/> (zero for a still image).</summary>
    public static float4 FrameOf(DecalAtlas? atlas, bool animate, double speed, double clockMs)
        => RectOf(atlas, FrameIndexOf(atlas, animate, speed, clockMs));

    private static int FrameIndexOf(DecalAtlas? atlas, bool animate, double speed, double clockMs)
        => atlas is { IsAnimated: true } && animate ? atlas.FrameAt(clockMs * ClampSpeed(speed)) : 0;

    private static float4 RectOf(DecalAtlas? atlas, int index)
    {
        if (atlas is not { IsAnimated: true })
            return default;
        var (u, v, width, height) = atlas.FrameRect(index);
        return new float4(u, v, width, height);
    }

    /// <summary>Not drawn while it is being placed again (the preview stands in for it).</summary>
    public bool Hidden;

    /// <summary>Anchor resolved, image resident and this frame's matrices composed.</summary>
    public bool Live;

    public DecalDraw Draw;

    /// <summary>
    /// Re-finds the anchor part. Its stored address finds it after a load (runtime ids change); its
    /// runtime id finds it after staging moved it to another vessel, when the address is re-captured.
    /// </summary>
    /// <param name="searchOtherVessels">Allow the (costlier) search of every vessel for a part that moved.</param>
    public void Resolve(CelestialSystem? system, bool searchOtherVessels)
    {
        var vehicle = system?.Get(VehicleId) as Vehicle;
        if (vehicle is { IsDisposed: false })
        {
            var part = PartAddress.Resolve(vehicle, TreePath, SubPartPath);
            if (part != null && (PartInstanceId == 0 || part.InstanceId == PartInstanceId)
                && (PartTemplateId.Length == 0 || part.Template.Id == PartTemplateId))
            {
                Vehicle = vehicle;
                Part = part;
                PartInstanceId = part.InstanceId;
                return;
            }
        }

        Vehicle = null;
        Part = null;
        if (!searchOtherVessels || PartInstanceId == 0 || system?.All.UnsafeAsList() is not { } all)
            return;
        foreach (var astronomical in all)
        {
            if (astronomical is not Vehicle other || other.IsDisposed)
                continue;
            if (PartRaycast.FindPart(other, PartInstanceId) is not { } moved
                || !PartAddress.TryCapture(other, moved, out var tree, out var sub))
                continue;
            VehicleId = other.Id;
            TreePath = tree;
            SubPartPath = sub;
            Vehicle = other;
            Part = moved;
            return;
        }
    }

    /// <summary>Takes where and how <paramref name="placed"/> sits (its anchor, turn, flips and size); keeps the rest.</summary>
    public void MoveTo(PlacedLogo placed)
    {
        VehicleId = placed.VehicleId;
        TreePath = placed.TreePath;
        SubPartPath = placed.SubPartPath;
        PartTemplateId = placed.PartTemplateId;
        PartInstanceId = placed.PartInstanceId;
        Position = placed.Position;
        Normal = placed.Normal;
        Up = placed.Up;
        RollDeg = placed.RollDeg;
        FlipX = placed.FlipX;
        FlipY = placed.FlipY;
        Width = placed.Width;
        Height = placed.Height;
        Depth = placed.Depth;
        Wrapped = placed.Wrapped;
        WrapCentre = placed.WrapCentre;
        WrapAxis = placed.WrapAxis;
        EditorPartId = placed.EditorPartId;
        EditorShape = double.NaN;
        Vehicle = null;
        Part = placed.Part;
        Live = false;
    }

    /// <summary>The stored part of this logo at another address (runtime state left behind): for saving a design.</summary>
    public PlacedLogo CopyAt(string vehicleId, int[] treePath, int[] subPartPath) => new()
    {
        Brand = Brand, LogoFile = LogoFile, ImagePath = ImagePath, VehicleId = vehicleId, TreePath = treePath,
        SubPartPath = subPartPath, PartTemplateId = PartTemplateId, Position = Position, Normal = Normal, Up = Up,
        RollDeg = RollDeg, FlipX = FlipX, FlipY = FlipY, Width = Width, Height = Height, Depth = Depth, Alpha = Alpha,
        Wrapped = Wrapped, WrapCentre = WrapCentre, WrapAxis = WrapAxis, Auto = Auto, Animate = Animate, AnimationSpeed = AnimationSpeed,
    };

    /// <summary>
    /// Lays a flat-composed <paramref name="draw"/> round the hull: the cylinder about <paramref name="centre"/> and
    /// <paramref name="axis"/> in the part's frame. Left flat if that cylinder is degenerate.
    /// </summary>
    public static void WrapDraw(ref DecalDraw draw, double3 position, double3 centre, double3 axis, double width,
        double height, double depth, in double4x4 partMatrix)
    {
        var anchorEgo = double3.Transform(position, partMatrix);
        var centreEgo = double3.Transform(centre, partMatrix);
        var axisEgo = double3.Transform(centre + axis, partMatrix) - centreEgo;
        DecalFrame.TryWrap(ref draw, anchorEgo, centreEgo, axisEgo, width, height, depth);
    }

    /// <summary>Composes this frame's draw against <paramref name="camera"/>; false leaves the logo dormant.</summary>
    public bool Compose(Camera camera)
    {
        if (Vehicle is not { } vehicle)
            return false;
        var vehicleMatrix = vehicle.GetMatrixAsmb2Ego(camera);
        return ComposeOn(in vehicleMatrix);
    }

    /// <summary>Composes this frame's draw on a craft placed in ego space by <paramref name="craftMatrix"/>.</summary>
    public bool ComposeOn(in double4x4 craftMatrix)
    {
        if (Part is not { } part || TextureHandle < 0)
            return false;
        var partMatrix = part.MatrixAsmb2Ego(in craftMatrix);
        if (!DecalFrame.TryComposeOnScaledSurface(Position, Normal, Up, RollDeg, Width, Height, Depth, in partMatrix,
                out var draw))
            return false;
        if (Wrapped)
            WrapDraw(ref draw, Position, WrapCentre, WrapAxis, Width, Height, Depth, in partMatrix);
        draw.TextureId = (uint)TextureHandle;
        draw.Alpha = (float)Math.Clamp(Alpha, 0, 1);
        draw.UvScale = new float2(FlipX ? -1f : 1f, FlipY ? -1f : 1f);
        draw.UvRect = FrameRect;
        Draw = draw;
        return true;
    }
}

/// <summary>Save-stable part addresses: indices through <c>TreeChildren</c> from the root, then through <c>SubParts</c>.</summary>
internal static class PartAddress
{
    public static bool TryCapture(Vehicle vehicle, Part target, out int[] treePath, out int[] subPartPath)
    {
        treePath = Array.Empty<int>();
        subPartPath = Array.Empty<int>();
        return vehicle.Parts.Root is { } root && TryCapture(root, target, out treePath, out subPartPath);
    }

    /// <summary>The address of <paramref name="target"/> from <paramref name="root"/>, the root of any part tree.</summary>
    public static bool TryCapture(Part root, Part target, out int[] treePath, out int[] subPartPath)
    {
        treePath = Array.Empty<int>();
        subPartPath = Array.Empty<int>();
        var tree = new List<int>();
        var sub = new List<int>();
        if (!FindInTree(root, target, tree, sub))
            return false;
        treePath = tree.ToArray();
        subPartPath = sub.ToArray();
        return true;
    }

    private static bool FindInTree(Part part, Part target, List<int> tree, List<int> sub)
    {
        if (FindInSubParts(part, target, sub))
            return true;
        for (var i = 0; i < part.TreeChildren.Count; i++)
        {
            tree.Add(i);
            if (FindInTree(part.TreeChildren[i], target, tree, sub))
                return true;
            tree.RemoveAt(tree.Count - 1);
        }
        return false;
    }

    /// <summary>The sub-part indices from <paramref name="fullPart"/> down to <paramref name="target"/> (empty for itself).</summary>
    public static bool TryCaptureSubPath(Part fullPart, Part target, out int[] subPartPath)
    {
        subPartPath = Array.Empty<int>();
        var sub = new List<int>();
        if (!FindInSubParts(fullPart, target, sub))
            return false;
        subPartPath = sub.ToArray();
        return true;
    }

    private static bool FindInSubParts(Part part, Part target, List<int> sub)
    {
        if (ReferenceEquals(part, target))
            return true;
        var subParts = part.SubParts;
        for (var i = 0; i < subParts.Length; i++)
        {
            sub.Add(i);
            if (FindInSubParts(subParts[i], target, sub))
                return true;
            sub.RemoveAt(sub.Count - 1);
        }
        return false;
    }

    public static Part? Resolve(Vehicle vehicle, int[] treePath, int[] subPartPath)
        => vehicle.Parts.Root is { } root ? Resolve(root, treePath, subPartPath) : null;

    /// <summary>The part at an address from <paramref name="root"/>, the root of any part tree; null when it leads nowhere.</summary>
    public static Part? Resolve(Part root, int[] treePath, int[] subPartPath)
    {
        var part = root;
        if (treePath.Length > 256 || subPartPath.Length > 64)
            return null;
        foreach (var index in treePath)
        {
            if (index < 0 || index >= part.TreeChildren.Count)
                return null;
            part = part.TreeChildren[index];
        }
        return ResolveSubPath(part, subPartPath);
    }

    /// <summary>The sub-part of <paramref name="part"/> at <paramref name="subPartPath"/>; null when it leads nowhere.</summary>
    public static Part? ResolveSubPath(Part part, int[] subPartPath)
    {
        if (subPartPath.Length > 64)
            return null;
        foreach (var index in subPartPath)
        {
            var subParts = part.SubParts;
            if (index < 0 || index >= subParts.Length)
                return null;
            part = subParts[index];
        }
        return part;
    }
}
