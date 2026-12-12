using System;
using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.Ui;

namespace MeowSci.PebblesLib;

public sealed partial class WorkshopEditor
{
    private static readonly string[] PrimitiveNames = { "Box", "Sphere", "Capsule", "Cylinder" };
    private static readonly string[] AxisNames = { "X", "Y", "Z" };

    private readonly ConsoleFilterCombo _colliderCombo = new("pebbles-collider"), _hullCombo = new("pebbles-hull");

    private bool Fits => !_stale && _preview.IsReady;

    private void Inspector()
    {
        MeshSection();
        CollidersSection();
        if (Selected is { } selected) ColliderSection(selected);
        ViewSection();
        FinishNumeric();
    }

    private void MeshSection()
    {
        ConsoleUi.Section("Mesh", first: true);
        ConsoleUi.Hint(_state.Object.Name);
        ConsoleUi.Gap();
        var before = RecipeCopy.Clone(_state.Object);
        var transform = _state.Object.Transform;
        float scale = transform.Scale.X;
        if (ConsoleUi.DragRow("Scale", "ws-scale", ref scale, .001f, 10000f, .01f, 3, " x", "Resizes the colliders too."))
        {
            try { ClutterAuthoring.SetScale(_state.Object, scale); NumericChanged(before, true); }
            catch (Exception ex) { _message = ex.Message; }
        }
        if (!ConsoleUi.Button("PUT ON GROUND", ConsoleUi.ButtonColumn(2), id: "ws-ground", enabled: Fits,
                tip: "Moves the mesh and its colliders so the lowest point touches the ground.")) return;
        float shift = -_preview.BoundsMin.Y;
        Edit(() =>
        {
            transform.Position = Vec3.From(transform.Position.Vector + Vector3.UnitY * shift);
            foreach (var c in _state.Object.Colliders) c.Position = Vec3.From(c.Position.Vector + Vector3.UnitY * shift);
        }, true);
    }

    private void CollidersSection()
    {
        var colliders = _state.Object.Colliders;
        ConsoleUi.Section($"Colliders ({colliders.Count})");
        bool solid = _state.Object.Collision == CollisionPolicy.Custom;
        if (ConsoleUi.CheckboxRow("Solid", "ws-solid", ref solid))
            Edit(() => _state.Object.Collision = solid ? CollisionPolicy.Custom : CollisionPolicy.None);
        int kind = _state.NewColliderKind;
        if (ConsoleUi.ComboRow("New shape", "ws-shape", PrimitiveNames, ref kind)) _state.NewColliderKind = kind;
        if (ConsoleUi.Button("ADD SHAPE", ConsoleUi.ButtonColumn(2), colliders.Count == 0 ? ConsoleButton.Primary : ConsoleButton.Normal, "ws-add", Fits,
                "Adds one that fits round the mesh."))
            Edit(() =>
            {
                var collider = WorkshopColliders.Fit((ColliderKind)_state.NewColliderKind, _preview.BoundsMin, _preview.BoundsMax);
                colliders.Add(collider); _state.SelectedColliderId = collider.Id;
                _state.Object.Collision = CollisionPolicy.Custom;
            });
    }

    private void ColliderSection(ColliderRecipe collider)
    {
        ConsoleUi.Section("Selected collider");
        var colliders = _state.Object.Colliders;
        if (colliders.Count > 1 && _colliderCombo.Row("Collider", colliders, static c => $"{c.Name} ({c.Kind})", colliders.IndexOf(collider), out int picked))
        { CancelGesture(); _state.SelectedColliderId = colliders[picked].Id; return; }

        if (_nameId != collider.Id) { _name.Value16 = collider.Name; _nameId = collider.Id; }
        var before = RecipeCopy.Clone(_state.Object);
        bool changed = false;
        if (ConsoleUi.TextRow("Name", "ws-name", _name)) { collider.Name = _name.ToString(); changed = true; }
        bool enabled = collider.Enabled, visible = collider.Visible;
        if (ConsoleUi.CheckboxRow("Solid", "ws-enabled", ref enabled)) { collider.Enabled = enabled; changed = true; }
        if (ConsoleUi.CheckboxRow("Show outline", "ws-visible", ref visible)) { collider.Visible = visible; changed = true; }
        changed |= VectorRow("Centre", "ws-centre", collider.Position, v => collider.Position = v, .01f, " m");
        changed |= VectorRow("Rotation", "ws-rotation", collider.RotationDegrees, v => collider.RotationDegrees = v, .5f, "°");
        if (collider.Kind == ColliderKind.Box)
            changed |= VectorRow("Size", "ws-size", collider.Dimensions, v => collider.Dimensions = v, .01f, " m", .001f, 100000f);
        else if (collider.Kind != ColliderKind.ConvexHull)
        {
            float diameter = collider.Dimensions.X, height = collider.Dimensions.Y;
            changed |= ConsoleUi.DragRow("Diameter", "ws-diameter", ref diameter, .001f, 100000f, .01f, 2, " m");
            if (collider.Kind != ColliderKind.Sphere)
            {
                changed |= ConsoleUi.DragRow("Height", "ws-height", ref height, .001f, 100000f, .01f, 2, " m");
                if (collider.Kind == ColliderKind.Capsule) height = Math.Max(height, diameter);
            }
            collider.Dimensions = new Vec3(diameter, height, diameter);
        }
        else
        {
            if (_assets is { } assets && _hullCombo.Row("Hull of mesh", assets.MeshIds, ClutterAssets.MeshLabel,
                    Array.IndexOf(assets.MeshIds, collider.HullMeshId), out int hull, ClutterAssets.MeshLabel(collider.HullMeshId),
                    tip: "The collider is the hull round this mesh, without its hollows."))
                Edit(() => collider.HullMeshId = assets.ResolveSelection(assets.MeshIds[hull]), true);
            changed |= VectorRow("Hull scale", "ws-hull-scale", collider.HullScale, value => collider.HullScale = value, .01f, " x", .001f, 10000f);
        }
        if (changed) NumericChanged(before, false);

        float column = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("FIT TO MESH", column, id: "ws-fit", enabled: Fits && collider.Kind != ColliderKind.ConvexHull))
            Edit(() =>
            {
                var fit = WorkshopColliders.Fit(collider.Kind, _preview.BoundsMin, _preview.BoundsMax);
                collider.Position = fit.Position; collider.Dimensions = fit.Dimensions; collider.RotationDegrees = Vec3.Zero;
            });
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DUPLICATE", column, id: "ws-duplicate"))
            Edit(() => { var copy = RecipeCopy.Clone(collider); copy.Id = Guid.NewGuid().ToString("N"); copy.Name += " copy";
                colliders.Add(copy); _state.SelectedColliderId = copy.Id; });
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DELETE", column, ConsoleButton.Danger, "ws-delete"))
            Edit(() => { colliders.Remove(collider); _state.SelectedColliderId = ""; });
        ConsoleUi.Gap();
        int mirrorAxis = _state.MirrorAxis;
        if (ConsoleUi.ChoiceRow("Mirror along", "ws-mirror-axis", AxisNames, ref mirrorAxis)) _state.MirrorAxis = mirrorAxis;
        if (ConsoleUi.Button("ADD MIRRORED COPY", ConsoleUi.ButtonColumn(2), id: "ws-mirror"))
            Edit(() => { var copy = WorkshopColliders.Mirror(collider, _state.MirrorAxis); colliders.Add(copy); _state.SelectedColliderId = copy.Id; });
    }

    private void ViewSection()
    {
        ConsoleUi.Section("View and handles");
        bool mesh = _state.ShowMesh, colliders = _state.ShowColliders, local = _state.LocalAxes, snap = _state.Snap;
        if (ConsoleUi.CheckboxRow("Show mesh", "ws-show-mesh", ref mesh)) _state.ShowMesh = mesh;
        if (ConsoleUi.CheckboxRow("Show colliders", "ws-show-colliders", ref colliders)) _state.ShowColliders = colliders;
        if (ConsoleUi.CheckboxRow("Turn handles with collider", "ws-local", ref local)) _state.LocalAxes = local;
        if (ConsoleUi.CheckboxRow("Snap", "ws-snap", ref snap, "Dragging a handle moves in steps.")) _state.Snap = snap;
        if (!snap) return;
        float move = _state.MoveSnap, angle = _state.AngleSnap, size = _state.SizeSnap;
        if (ConsoleUi.DragRow("Move step", "ws-snap-move", ref move, .001f, 100f, .01f, 3, " m")) _state.MoveSnap = move;
        if (ConsoleUi.DragRow("Rotate step", "ws-snap-angle", ref angle, .1f, 180f, 1f, 1, "°")) _state.AngleSnap = angle;
        if (ConsoleUi.DragRow("Resize step", "ws-snap-size", ref size, .001f, 100f, .01f, 3, " m")) _state.SizeSnap = size;
    }

    private static bool VectorRow(string label, string id, Vec3 current, Action<Vec3> assign, float speed, string unit, float min = 0, float max = 0)
    {
        var value = new float3(current.X, current.Y, current.Z);
        if (!ConsoleUi.Drag3Row(label, id, ref value, min, max, speed, 2, unit)) return false;
        assign(new(value.X, value.Y, value.Z)); return true;
    }
}
