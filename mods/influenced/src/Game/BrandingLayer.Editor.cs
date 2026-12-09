using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Logos in the vehicle editor and on saved designs (docs/vehicle-editor.md). The editor's craft is a part tree,
/// not a vessel: its logos are anchored by the editor's own part ids (which survive undo and redo) and composed
/// with the editor's matrix. Saving a design writes its logos beside it; loading the design in the editor brings
/// them back; launching it, from the editor or from the launch menu, hands the new vessel its own copy.
/// </summary>
internal sealed partial class BrandingLayer
{
    /// <summary><see cref="PlacedLogo.VehicleId"/> of a logo on the editor's craft.</summary>
    public const string EditorTargetId = "<editor>";

    /// <summary>The logos of a design, written into its save folder beside vehicle.xml.</summary>
    public const string DesignFileName = "influenced-logos.json";

    private static readonly AccessTools.FieldRef<VehicleEditor, EditorPartIds>? EditorPartIdsField =
        AccessTools.FieldRefAccess<VehicleEditor, EditorPartIds>("_partIds");

    /// <summary>A saved design a part tree came from (or was saved as).</summary>
    private sealed class DesignTag
    {
        public required string Name;

        /// <summary>The save folder; its <see cref="DesignFileName"/> holds the logos.</summary>
        public required string Folder;

        /// <summary>A player's save (not one of the game's stock craft): may fall back to the mod's copy.</summary>
        public required bool PlayerSave;

        /// <summary>Its logos are already on the editor's craft (or the design was just saved from it).</summary>
        public bool Imported;
    }

    private readonly string _designsDirectory;
    private readonly List<PlacedLogo> _editorLogos = new();
    private readonly ConditionalWeakTable<PartTree, DesignTag> _treeDesigns = new();
    private readonly ConditionalWeakTable<Part, DesignTag> _rootDesigns = new();
    private readonly HashSet<string> _designLaunches = new(StringComparer.Ordinal);
    private VehicleEditor? _openEditor;

    // The design the editor's craft was loaded as, and its root's editor id: undo and redo rebuild the tree as a new
    // object, which must keep the name (its logos follow by part id anyway).
    private DesignTag? _craftDesign;
    private int _craftDesignRootId;
    private string? _editedVehicleId;

    /// <summary>The logos on the editor's craft (and loose parts) while the editor is open.</summary>
    public IReadOnlyList<PlacedLogo> EditorLogos => _editorLogos;

    /// <summary>Where a logo's PNG is when the stored path is gone (a design from another machine): brand, file → path.</summary>
    public Func<string, string, string?>? FindBrandImage;

    /// <summary>What the last design save or launch did, for the window and the test harness.</summary>
    public string LastDesignEvent { get; private set; } = "";

    /// <summary>Logos removed in the editor because their part was deleted or taken off the craft (since load).</summary>
    public int EditorLogosDropped { get; private set; }

    private readonly List<PlacedLogo> _droppedEditorLogos = new();

    /// <summary>The saved design name of the editor's craft, or null while it has never been saved or loaded.</summary>
    public string? EditorDesignName(VehicleEditor editor)
        => editor.EditingSpace.Parts is { } tree && _treeDesigns.TryGetValue(tree, out var tag) ? tag.Name : null;

    /// <summary>True (once) when <paramref name="vehicleId"/> was launched wearing its design's logos: no auto apply.</summary>
    public bool TakeDesignLaunch(string vehicleId) => _designLaunches.Remove(vehicleId);

    // ---- the editor's frame ------------------------------------------------------------------

    private int UpdateEditor(VehicleEditor editor, Camera? camera, bool search)
    {
        if (!ReferenceEquals(editor, _openEditor))
            OnEditorOpened(editor);
        if (EditorPartIdsField is null)
            return 0;
        var ids = EditorPartIdsField(editor);
        KeepCraftDesign(editor, ids);
        ImportDesigns(editor, ids);
        EnsureDrawCapacity(_editorLogos.Count + 1);
        var matrix = camera != null ? editor.EditingSpace.GetMatrixAsmb2Ego(camera) : default;
        var live = 0;
        _shapes.Clear();
        for (var i = 0; i < _editorLogos.Count; i++)
        {
            var logo = _editorLogos[i];
            if (!ResolveInEditor(logo, editor, ids))
            {
                _droppedEditorLogos.Add(logo);
                continue;
            }
            RetryImage(logo, search);
            logo.Live = camera != null && logo.ComposeOn(in matrix);
            if (!logo.Live)
                continue;
            live++;
            if (logo.Draw.DistanceEgo <= MaxDrawDistance)
                _draws[_drawCount++] = logo.Draw;
        }
        if (_droppedEditorLogos.Count > 0)
            DropEditorLogos();
        return live;
    }

    /// <summary>
    /// Removes the logos whose part an edit took off the craft (deleted, dragged off into a loose group, or undone
    /// away) or rescaled. Kept simple on purpose: no waiting for the part to come back, no re-mapping onto another part.
    /// </summary>
    private void DropEditorLogos()
    {
        var count = _droppedEditorLogos.Count;
        Remove(_droppedEditorLogos);
        _droppedEditorLogos.Clear();
        EditorLogosDropped += count;
        LastDesignEvent = $"Removed {count} logo(s): their part was deleted, taken off the craft, rescaled or rearranged.";
        Console.WriteLine($"influenced: {LastDesignEvent}");
    }

    /// <summary>Remembers which design the craft is, and tags its rebuilt tree after an undo or redo.</summary>
    private void KeepCraftDesign(VehicleEditor editor, EditorPartIds ids)
    {
        if (editor.EditingSpace.Parts is not { IsDisposed: false, Root: { } root } tree)
            return;
        if (_treeDesigns.TryGetValue(tree, out var tag))
        {
            _craftDesign = tag;
            _craftDesignRootId = ids.IdOf(root);
        }
        else if (_craftDesign != null && ids.IdOf(root) == _craftDesignRootId)
            _treeDesigns.AddOrUpdate(tree, _craftDesign);
    }

    /// <summary>The editor opened: an existing vessel opened in it brings its logos along.</summary>
    private void OnEditorOpened(VehicleEditor editor)
    {
        _openEditor = editor;
        _craftDesign = null;
        _editorLogos.Clear();
        _editedVehicleId = null;
        if (editor.ExistingVehicle is not { IsDisposed: false } vehicle || EditorPartIdsField is null)
            return;
        _editedVehicleId = vehicle.Id;
        // The vessel's own logos come along below; the design it was launched from (if any) must not add its again.
        if (vehicle.Parts is { } tree && _treeDesigns.TryGetValue(tree, out var tag))
            tag.Imported = true;
        var ids = EditorPartIdsField(editor);
        var moved = 0;
        for (var i = 0; i < _logos.Count; i++)
        {
            var logo = _logos[i];
            if (logo.VehicleId != vehicle.Id)
                continue;
            var part = PartAddress.Resolve(vehicle, logo.TreePath, logo.SubPartPath);
            if (part == null || (logo.PartTemplateId.Length > 0 && part.Template.Id != logo.PartTemplateId))
                continue; // dormant: stays a vessel logo
            logo.EditorPartId = ids.IdOf(TreePart(part));
            logo.EditorShape = double.NaN;
            logo.VehicleId = EditorTargetId;
            logo.Vehicle = null;
            logo.Part = part;
            _editorLogos.Add(logo);
            _logos.RemoveAt(i--);
            moved++;
        }
        if (moved > 0)
        {
            RequestSave();
            Console.WriteLine($"influenced: {moved} logo(s) of {vehicle.Id} moved into the vehicle editor");
        }
    }

    /// <summary>
    /// <c>VehicleEditor.Dispose</c> ran: every editor logo whose part now belongs to a vessel (the launched one, the
    /// edited one, or one split off) becomes that vessel's logo; logos on parts left behind go with them.
    /// </summary>
    public void OnEditorClosed(VehicleEditor editor)
    {
        if (!ReferenceEquals(editor, _openEditor))
            return;
        _openEditor = null;
        _craftDesign = null;
        var receivers = new Dictionary<string, int>(StringComparer.Ordinal);
        var all = Universe.CurrentSystem?.All.UnsafeAsList();
        foreach (var logo in _editorLogos)
        {
            if (logo.Part is not { } part || all == null)
                continue;
            if (!TryFindVessel(all, part, out var vehicle, out var tree, out var sub))
                continue;
            logo.VehicleId = vehicle.Id;
            logo.TreePath = tree;
            logo.SubPartPath = sub;
            logo.PartInstanceId = part.InstanceId;
            logo.EditorPartId = 0;
            logo.Vehicle = vehicle;
            _logos.Add(logo);
            receivers[vehicle.Id] = receivers.GetValueOrDefault(vehicle.Id) + 1;
        }
        var dropped = _editorLogos.Count;
        _editorLogos.Clear();
        foreach (var (id, count) in receivers)
        {
            dropped -= count;
            if (id != _editedVehicleId)
            {
                _designLaunches.Add(id);
                LastDesignEvent = $"{id} launched with the craft's {count} logo(s).";
            }
            Console.WriteLine($"influenced: {count} logo(s) from the vehicle editor now on {id}");
        }
        if (dropped > 0)
            Console.WriteLine($"influenced: {dropped} editor logo(s) dropped with the craft they were on");
        _editedVehicleId = null;
        RequestSave();
        Reconcile();
    }

    private static bool TryFindVessel(List<Astronomical> all, Part part, out Vehicle vehicle, out int[] treePath,
        out int[] subPartPath)
    {
        var tree = TreePart(part).Tree;
        // The vessel that owns the part's tree first, then any vessel (a tree the game replaced while launching).
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var astronomical in all)
            {
                if (astronomical is not Vehicle { IsDisposed: false } candidate
                    || (pass == 0 && !ReferenceEquals(candidate.Parts, tree)))
                    continue;
                if (PartAddress.TryCapture(candidate, part, out treePath, out subPartPath))
                {
                    vehicle = candidate;
                    return true;
                }
            }
        }
        vehicle = null!;
        treePath = subPartPath = Array.Empty<int>();
        return false;
    }

    private bool TryAnchorInEditor(VehicleEditor editor, Part part, PlacedLogo logo)
    {
        if (EditorPartIdsField is null)
            return false;
        var full = TreePart(part);
        if (!PartAddress.TryCaptureSubPath(full, part, out var sub))
            return false;
        logo.VehicleId = EditorTargetId;
        logo.EditorPartId = EditorPartIdsField(editor).IdOf(full);
        logo.SubPartPath = sub;
        logo.TreePath = Array.Empty<int>();
        logo.PartInstanceId = part.InstanceId;
        logo.Part = part;
        return true;
    }

    /// <summary>
    /// Keeps <paramref name="logo"/> on its part: the same object while it is on the craft or a loose part, else
    /// (after undo or redo rebuilt the parts) the part the editor gave the same id. A part that is gone is looked for
    /// again only now and then, since undo may bring it back.
    /// </summary>
    /// <summary>
    /// Keeps <paramref name="logo"/> on its part while that part is attached to the craft. An undo or redo
    /// rebuilds parts as new objects with the same editor id, so a lost part is looked up again by id; false when
    /// it is no longer on the craft at all.
    /// </summary>
    private static bool ResolveInEditor(PlacedLogo logo, VehicleEditor editor, EditorPartIds ids)
    {
        if (logo.Part is not { } part || !IsOnCraft(editor, TreePart(part).Tree))
        {
            logo.Part = FindEditorPart(editor, ids, logo.EditorPartId, logo.SubPartPath, logo.PartTemplateId);
            if (logo.Part is not { } found)
                return false;
            part = found;
        }
        // Moving or turning a whole part carries its logos along (they live in its frame). Rescaling it, or moving,
        // turning or rescaling any of its sub-parts, changes the surfaces a logo is projected onto, so it removes
        // the part's logos instead.
        var shape = ShapeOf(TreePart(part));
        if (double.IsNaN(logo.EditorShape))
            logo.EditorShape = shape;
        return shape == logo.EditorShape;
    }

    // Shape checksums of this frame, one per part (a part can carry dozens of logos and hundreds of sub-parts).
    private static readonly Dictionary<Part, double> _shapes = new();

    private static double ShapeOf(Part fullPart)
    {
        if (_shapes.TryGetValue(fullPart, out var known))
            return known;
        var scale = fullPart.Scale;
        var sum = scale.X * 17.0 + scale.Y * 19.0 + scale.Z * 23.0;
        var index = 1;
        AddSubParts(fullPart, ref sum, ref index);
        _shapes[fullPart] = sum;
        return sum;

        static void AddSubParts(Part part, ref double sum, ref int index)
        {
            foreach (var sub in part.SubParts)
            {
                var p = sub.PositionParentAsmb;
                var q = sub.Asmb2ParentAsmb;
                var s = sub.Scale;
                sum += index++ * (p.X + p.Y * 2.0 + p.Z * 3.0 + q.X * 5.0 + q.Y * 7.0 + q.Z * 11.0 + q.W * 13.0
                                  + s.X * 17.0 + s.Y * 19.0 + s.Z * 23.0);
                AddSubParts(sub, ref sum, ref index);
            }
        }
    }

    private static Part? FindEditorPart(VehicleEditor editor, EditorPartIds ids, int partId, int[] subPartPath,
        string templateId)
    {
        return FindIn(editor.EditingSpace.Parts);

        Part? FindIn(PartTree? tree)
        {
            if (tree is not { IsDisposed: false })
                return null;
            foreach (var full in tree.Parts)
            {
                if (ids.IdOf(full) != partId)
                    continue;
                var part = PartAddress.ResolveSubPath(full, subPartPath);
                return part != null && (templateId.Length == 0 || part.Template.Id == templateId) ? part : null;
            }
            return null;
        }
    }

    /// <summary>Only the craft itself carries logos: not loose part groups, not parts being dragged.</summary>
    private static bool IsOnCraft(VehicleEditor editor, PartTree? tree)
        => tree is { IsDisposed: false } && ReferenceEquals(tree, editor.EditingSpace.Parts);

    /// <summary>The part in the tree that <paramref name="part"/> belongs to (itself unless it is a sub-part).</summary>
    private static Part TreePart(Part part)
    {
        while (part.PartParent is { } parent)
            part = parent;
        return part;
    }

    // ---- saved designs -----------------------------------------------------------------------

    /// <summary>A saved design was read into <paramref name="tree"/> (editor load, launch menu, its preview).</summary>
    public void OnDesignLoaded(string name, string folder, PartTree tree)
    {
        var tag = new DesignTag
        {
            Name = name,
            Folder = folder,
            PlayerSave = IsUnder(folder, VehicleSaves.SaveFolderPath),
        };
        _treeDesigns.AddOrUpdate(tree, tag);
        _rootDesigns.AddOrUpdate(tree.Root, tag);
    }

    /// <summary>
    /// The editor saved <paramref name="tree"/> as design <paramref name="name"/> in <paramref name="folder"/>: its
    /// logos (those on its parts) go into the folder beside it, and a copy into the mod's designs folder.
    /// </summary>
    public void OnDesignSaved(string name, string folder, PartTree tree)
    {
        var logos = new List<PlacedLogo>();
        foreach (var logo in _editorLogos)
        {
            if (logo.Part is not { } part || !ReferenceEquals(TreePart(part).Tree, tree)
                || !PartAddress.TryCapture(tree.Root, part, out var treePath, out var subPath))
                continue;
            logos.Add(logo.CopyAt(name, treePath, subPath));
        }
        var copy = DesignCopyPath(name);
        try
        {
            if (logos.Count > 0)
            {
                PlacedLogoFile.Save(Path.Combine(folder, DesignFileName), logos);
                PlacedLogoFile.Save(copy, logos);
            }
            else if (File.Exists(copy))
                File.Delete(copy); // or a stale copy would brand the design again
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"influenced: saving the logos of design '{name}' failed: {ex.Message}");
        }
        var tag = new DesignTag { Name = name, Folder = folder, PlayerSave = true, Imported = true };
        _treeDesigns.AddOrUpdate(tree, tag);
        _rootDesigns.AddOrUpdate(tree.Root, tag);
        LastDesignEvent = $"Saved {logos.Count} logo(s) with design '{name}'.";
        Console.WriteLine($"influenced: {LastDesignEvent}");
    }

    /// <summary>
    /// The launch menu created vessel <paramref name="vehicleId"/> from <paramref name="root"/>: when that tree
    /// came from a saved design with logos, the vessel gets its own copy of them. Returns how many.
    /// </summary>
    public int OnVehicleCreated(string vehicleId, Part? root)
    {
        if (root == null || !_rootDesigns.TryGetValue(root, out var tag))
            return 0;
        var logos = ReadDesign(tag);
        if (logos.Count == 0)
            return 0;
        RemoveFromVehicle(vehicleId, autoOnly: false); // logos left from an earlier vessel of the same name
        foreach (var logo in logos)
        {
            logo.VehicleId = vehicleId;
            Add(logo);
        }
        _designLaunches.Add(vehicleId);
        LastDesignEvent = $"{vehicleId} launched with design '{tag.Name}': {logos.Count} logo(s).";
        Console.WriteLine($"influenced: {LastDesignEvent}");
        return logos.Count;
    }

    /// <summary>Brings the logos of every design newly loaded into the editor onto its parts.</summary>
    private void ImportDesigns(VehicleEditor editor, EditorPartIds ids)
    {
        // Only the craft: a design loaded as a loose part group brings no logos (they would be dropped at once).
        // If that group becomes the craft later, its logos come then.
        Import(editor.EditingSpace.Parts);

        void Import(PartTree? tree)
        {
            if (tree is not { IsDisposed: false } || !_treeDesigns.TryGetValue(tree, out var tag) || tag.Imported)
                return;
            tag.Imported = true;
            var imported = 0;
            foreach (var logo in ReadDesign(tag))
            {
                var part = PartAddress.Resolve(tree.Root, logo.TreePath, logo.SubPartPath);
                if (part == null || (logo.PartTemplateId.Length > 0 && part.Template.Id != logo.PartTemplateId))
                    continue;
                logo.VehicleId = EditorTargetId;
                logo.EditorPartId = ids.IdOf(TreePart(part));
                logo.PartInstanceId = part.InstanceId;
                logo.Part = part;
                Add(logo);
                imported++;
            }
            LastDesignEvent = $"Loaded design '{tag.Name}' with {imported} logo(s).";
            Console.WriteLine($"influenced: {LastDesignEvent}");
        }
    }

    /// <summary>A design's logos: the file in its save folder, else (a player's save) the mod's copy.</summary>
    private List<PlacedLogo> ReadDesign(DesignTag tag)
    {
        var path = Path.Combine(tag.Folder, DesignFileName);
        if (!File.Exists(path))
            path = tag.PlayerSave ? DesignCopyPath(tag.Name) : "";
        if (path.Length == 0 || !File.Exists(path))
            return new List<PlacedLogo>();
        var logos = PlacedLogoFile.Load(path);
        foreach (var logo in logos)
        {
            if (!File.Exists(logo.ImagePath) && FindBrandImage?.Invoke(logo.Brand, logo.LogoFile) is { } found)
                logo.ImagePath = found;
        }
        return logos;
    }

    private string DesignCopyPath(string name) => Path.Combine(_designsDirectory, name + ".json");

    private static bool IsUnder(string path, string folder)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
