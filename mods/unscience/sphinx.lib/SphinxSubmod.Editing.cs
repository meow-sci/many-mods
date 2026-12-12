using System;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.PebblesLib;
using MeowSci.Ui;

namespace MeowSci.SphinxLib;

public sealed partial class SphinxSubmod
{
    private int _selectedId;
    private CollisionMode _editCollision;
    private float3 _editScale, _editRotation, _editOffset;
    private bool _editAlign, _editUniform = true;
    private string? _editPng;
    private TextureMapping _editMapping = TextureMapping.Identity;
    private readonly ConsoleFilterCombo _placedCombo = new("sphinx-static");
    private readonly ConsoleFilterCombo _editPngCombo = new("sphinx-edit-png");

    private void Select(SphinxEntry entry)
    {
        _selectedId = entry.Id; _editScale = entry.Scale; _editRotation = entry.Rotation;
        _editOffset = entry.Offset; _editAlign = entry.Align; _editPng = entry.Png;
        _editMapping = entry.Mapping; _editCollision = entry.Collision;
        _editUniform = entry.Scale.X == entry.Scale.Y && entry.Scale.Y == entry.Scale.Z;
    }
    private void RenderPlaced()
    {
        if (_entries.Count == 0)
        {
            ConsoleUi.Hint("Nothing placed yet.");
            return;
        }
        int current = _entries.FindIndex(e => e.Id == _selectedId);
        if (current < 0) Select(_entries[current = 0]);
        if (_placedCombo.Row("Static", _entries, static e => $"#{e.Id} {GlbIdentity.Label(e.MeshId)}, {e.Anchor.Body.Id}", current, out int picked)
            && picked != current) Select(_entries[current = picked]);
        RenderEditing(_entries[current]);

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button($"REMOVE ALL ({_entries.Count})", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "sphinx-clear"))
            _pending.Enqueue(Clear);
    }

    private void RenderEditing(SphinxEntry entry)
    {
        bool visible = entry.Visible;
        if (ConsoleUi.CheckboxRow("Visible", "sphinx-visible", ref visible, "A hidden static is not solid either.")) _pending.Enqueue(() =>
        {
            if (!_entries.Contains(entry)) return;
            entry.Visible = visible;
            if (!visible) SphinxPhysics.Detach(entry);
        });

        ConsoleUi.Section("Shape");
        bool transformChanged = TransformFields("sphinx-edit", ref _editScale, ref _editRotation, ref _editOffset, ref _editAlign, ref _editUniform);
        transformChanged |= CollisionRow("sphinx-edit-collision", ref _editCollision, entry.Collider?.Description);
        if (transformChanged) QueueTransformEdit(entry);
        else if (_pending.Count == 0 && (_editCollision != entry.Collision || _editScale != entry.Scale || _editRotation != entry.Rotation
            || _editOffset != entry.Offset || _editAlign != entry.Align))
        {
            if (Unapplied("sphinx-shape", () => QueueTransformEdit(entry)))
            {
                _editScale = entry.Scale; _editRotation = entry.Rotation; _editOffset = entry.Offset;
                _editAlign = entry.Align; _editCollision = entry.Collision;
                _editUniform = entry.Scale.X == entry.Scale.Y && entry.Scale.Y == entry.Scale.Z;
            }
        }

        ConsoleUi.Section("Texture");
        bool textureChanged = TextureRow(_editPngCombo, ref _editPng);
        textureChanged |= TextureFields("sphinx-edit-uv", ref _editMapping);
        if (textureChanged) QueueTextureEdit(entry);
        else if (_pending.Count == 0 && (_editPng != entry.Png || _editMapping != entry.Mapping))
        {
            if (Unapplied("sphinx-texture", () => QueueTextureEdit(entry))) { _editPng = entry.Png; _editMapping = entry.Mapping; }
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        float column = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("SNAP TO GROUND", column, id: "sphinx-snap", tip: "Puts it on the terrain below where it is now.")) QueueSnap(entry);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DUPLICATE", column, id: "sphinx-copy", tip: "Adds a copy beside it.")) QueueDuplicate(entry);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REMOVE", column, ConsoleButton.Danger, "sphinx-remove"))
            _pending.Enqueue(() => { if (_entries.Contains(entry)) Remove(entry); });
    }

    /// <summary>The last change was refused and the static still has its old settings: try again, or (true) take those back.</summary>
    private static bool Unapplied(string id, Action retry)
    {
        ConsoleUi.Warning("This change did not apply. The static keeps its last settings.");
        float column = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("TRY AGAIN", column, id: id + "-retry")) retry();
        ConsoleUi.SameLine();
        return ConsoleUi.Button("UNDO CHANGE", column, id: id + "-undo");
    }

    private void QueueSnap(SphinxEntry entry) => _pending.Enqueue(() =>
    {
        if (!_entries.Contains(entry)) return;
        // Translate the offset from the local surface basis into body-fixed coordinates.
        var radial = entry.Anchor.PositionCcf.NormalizeOrZero();
        var x = double3.Cross(double3.UnitZ, radial).NormalizeOrZero();
        if (x.LengthSquared() < .5) x = double3.Cross(double3.UnitY, radial).NormalizeOrZero();
        var up = entry.Align ? entry.Anchor.NormalCcf : radial;
        x = (x - up * double3.Dot(x,up)).NormalizeOrZero();
        var z = double3.Cross(x, up).NormalizeOrZero();
        var point = entry.Anchor.PositionCcf + x * entry.Offset.X + up * entry.Offset.Y + z * entry.Offset.Z;
        var anchor = GroundPlacement.At(entry.Anchor.Body, point);
        var replacement = BuildCollider(entry, entry.Collision, entry.Scale, entry.Rotation, new float3(0));
        ReplaceCollider(entry, replacement);
        entry.Anchor = anchor; entry.Offset = new float3(0); Select(entry);
        Say($"Snapped #{entry.Id} to the terrain.");
    });

    private void QueueDuplicate(SphinxEntry entry) => _pending.Enqueue(() =>
    {
        if (!_entries.Contains(entry)) return;
        if (_entries.Count >= 32) throw new InvalidOperationException("Remove a static before duplicating another.");
        var resource = new StaticModelResources(_assets, entry.MeshId, entry.Png, 8_000_000 - _entries.Sum(e => e.Model.VertexCount), entry.Mapping);
        var copy = new SphinxEntry { Id = _nextId++, MeshId = entry.MeshId, Png = entry.Png, Anchor = entry.Anchor,
            Align = entry.Align, Scale = entry.Scale, Rotation = entry.Rotation, Offset = entry.Offset, Model = resource, Mapping = entry.Mapping, Collision = entry.Collision, Visible = entry.Visible };
        copy.Offset.X += Math.Max(1, (resource.Max.X - resource.Min.X) * entry.Scale.X);
        try { copy.Collider = BuildCollider(copy, copy.Collision, copy.Scale, copy.Rotation, copy.Offset); }
        catch { resource.Dispose(); throw; }
        _entries.Add(copy); Select(copy); Say($"Duplicated as #{copy.Id}.");
    });

    private void QueueTransformEdit(SphinxEntry entry)
    {
        var collision = _editCollision;
        var scale = _editScale; var rotation = _editRotation; var offset = _editOffset; bool align = _editAlign;
        _pending.Enqueue(() =>
        {
            if (!_entries.Contains(entry)) return;
            _ = PlacementMath.GroundedLocal(entry.Model.Min, entry.Model.Max, SphinxEntry.Vector(scale), SphinxEntry.Vector(rotation), SphinxEntry.Vector(offset));
            var replacement = BuildCollider(entry, collision, scale, rotation, offset);
            ReplaceCollider(entry, replacement);
            entry.Collision = collision;
            entry.Scale = scale; entry.Rotation = rotation; entry.Offset = offset; entry.Align = align;
            Say("");
        });
    }

    private static void ReplaceCollider(SphinxEntry entry, StaticCollider? replacement)
    {
        try { SphinxPhysics.Detach(entry); entry.Collider?.Dispose(); }
        catch { replacement?.Dispose(); throw; }
        entry.Collider = replacement;
    }

    private void QueueTextureEdit(SphinxEntry entry)
    {
        string? png = _editPng;
        var mapping = _editMapping;
        _pending.Enqueue(() =>
        {
            if (!_entries.Contains(entry)) return;
            if (png != entry.Png)
            {
                // Build first: invalid images or UVs retain the complete previous material/mesh.
                var replacement = new StaticModelResources(_assets, entry.MeshId, png,
                    8_000_000 - _entries.Where(e => e != entry).Sum(e => e.Model.VertexCount), mapping);
                try { entry.Model.Dispose(); }
                catch { replacement.Dispose(); throw; }
                entry.Model = replacement;
            }
            else if (mapping != entry.Mapping) entry.Model.UpdateTextureMapping(mapping);
            entry.Png = png; entry.Mapping = mapping;
            Say("");
        });
    }
}
