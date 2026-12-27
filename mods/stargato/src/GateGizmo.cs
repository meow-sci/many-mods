using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Stargato;

// VehicleEditor owns Part selection, symmetry and undo. Use its native gizmo
// renderer and mesh picking directly, and write only the selected gate's mount.
internal sealed class GateGizmo : IDisposable
{
    internal readonly Tool Tool;
    private readonly GenericGizmo _gizmo;
    private readonly Mount _mount;
    private Gate _start;
    private float2 _press, _direction;
    private double _pixelsPerMetre;
    private double3 _centre, _axis;
    internal int Grabbed { get; private set; } = -1;
    internal int Hover { get; private set; } = -1;
    internal float Value { get; private set; }

    internal double3 Readout => Tool switch
    {
        Tool.Translate => _mount.Local.OffsetsFrom(_mount.Placed),
        Tool.Rotate => _mount.Local.AnglesFrom(_mount.Placed),
        _ => new double3(_mount.Scale * 100)
    };

    internal GateGizmo(Mount mount, Tool tool)
    {
        _mount = mount;
        Tool = tool;
        string mesh = tool switch
        {
            Tool.Translate => "ArrowMesh",
            Tool.Rotate => "CircleMesh",
            Tool.Scale => "BoxedArrowMesh",
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };
        _gizmo = new GenericGizmo(ModLibrary.Get<MeshReference>(mesh), GenericGizmo.Static.GenericGizmoRenderData, tool == Tool.Rotate ? 6 : 3);
    }

    internal GenericGizmo.PerSegmentData Segment(int axis) =>
        _gizmo.GetSegmentDataByViewport(Program.MainViewport)[axis];

    internal double Length { get; private set; }

    public void Dispose() => _gizmo.Dispose();

    internal void Cancel()
    {
        if (Grabbed >= 0) _mount.Local = _start;
    }

    private static doubleQuat Frame(Gate gate) =>
        doubleQuat.Normalize(doubleQuat.CreateFromRotationMatrix(new double4x4
        {
            X = new double4(gate.Right, 0), Y = new double4(gate.Up, 0),
            Z = new double4(gate.Normal, 0), W = double4.UnitW
        }));

    // Native segments are consumed by the gizmo pass every frame. Only submit
    // to the flight viewport, never to the remote portal cameras.
    private void Submit(Gate gate, Camera camera)
    {
        var segments = _gizmo.GetSegmentDataByViewport(Program.MainViewport);
        var frame = Frame(gate);
        var px = (camera.EgoToScreen(gate.Center + camera.GetRightEcl()) - camera.EgoToScreen(gate.Center)).Length();
        double size = Math.Clamp(camera.ScreenSize.Y * .15, 65, 165) / Math.Max(.001, px);
        Length = Tool == Tool.Scale ? size : size * 1.5;
        double scale = Length / _gizmo.Mesh.BoundingSphereRadius;
        bool hideEdge = Tool == Tool.Rotate && GameSettings.HideEdgeOnRotationRings();
        for (int i = 0; i < 3; i++)
        {
            ref var segment = ref segments[i];
            segment.Active = !hideEdge || i == Grabbed ||
                Math.Abs(double3.Dot(gate.Axis(i), gate.Center.Normalized())) >= .15;
            segment.PositionEgo = gate.Center;
            segment.Body2Cce = i switch
            {
                1 => doubleQuat.CreateFromAxisAngle(gate.Normal, Math.PI / 2) * frame,
                2 => doubleQuat.CreateFromAxisAngle(-gate.Up, Math.PI / 2) * frame,
                _ => frame
            };
            segment.Color = new double4(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0, .75);
            // The stock arrow runs along mesh X. Widen only the shaft and head.
            segment.Scale = Tool == Tool.Translate ? new double3(1, 1.5, 1.5) * scale : new double3(scale);
            if (Tool == Tool.Rotate)
            {
                // CircleMesh lies in YZ. Two overlapping rings widen the band
                // face-on, while increasing X thickens it when seen edge-on.
                // Both are native segments so picking covers the full band.
                segments[i + 3] = segment;
                segment.Scale = new double3(1.5, .985, .985) * scale;
                segments[i + 3].Scale = new double3(1.5, 1.015, 1.015) * scale;
            }
        }
    }

    // False returns to the ring. The click that chose the tool must never
    // count as a grab, even when a native handle lies under that wedge.
    internal bool Update(float2 mouse)
    {
        var viewport = Program.MainViewport;
        if (_mount.Resolve() is not { } surface || surface.Body != Mod.Body || !viewport.Visible) return false;
        var camera = viewport.GetCamera();
        var gate = surface.Gate.Transform(-surface.Body.GetPositionCce(camera), surface.Body.GetCcf2Cce());
        if (double3.Dot(gate.Center, camera.GetForwardEcl()) <= .01) return false;

        Hover = -1;
        if (Grabbed < 0)
        {
            Submit(gate, camera);
            var ray = camera.ScreenToEgoRay(mouse);
            if (!ImGui.GetIO().WantCaptureMouse && ImGui.IsMousePosValid() &&
                _gizmo.RaycastEgo(ray, viewport, out var t, out var index))
            {
                Hover = index % 3;
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                    Begin(gate, Hover, camera, mouse, ray.Origin + ray.Direction * t);
            }
            else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) return false;
        }
        if (Grabbed >= 0 && ImGui.IsMousePosValid())
        {
            var delta = mouse - _press;
            double pixels = delta.X * _direction.X + delta.Y * _direction.Y;
            if (Tool == Tool.Rotate)
            {
                double angle = pixels / _pixelsPerMetre;
                if (Radial(camera, mouse) is { } now && Radial(camera, _press) is { } from)
                    angle = Math.Atan2(double3.Dot(_axis, double3.Cross(from, now)), double3.Dot(from, now));
                Value = Gate.Snap((float)(angle * 180 / Math.PI));
                _mount.Local = _start.Turn(Grabbed, Value);
            }
            else if (Tool == Tool.Scale)
            {
                Value = Math.Clamp(MathF.Round(_start.Scale * 100 + (float)pixels * 1.5f), 50, 500);
                _mount.Local = _start.Resize(Value / 100);
            }
            else
            {
                Value = (float)(pixels / _pixelsPerMetre);
                _mount.Local = _start.Translate(Grabbed, Value);
            }
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) return false;
            // The handles and the portal must reflect the same mouse sample.
            if (_mount.Resolve() is not { } edited) return false;
            var pose = edited.Gate.Transform(-edited.Body.GetPositionCce(camera), edited.Body.GetCcf2Cce());
            if (double3.Dot(pose.Center, camera.GetForwardEcl()) <= .01)
            {
                Cancel();
                return false;
            }
            Submit(pose, camera);
        }
        int active = Grabbed >= 0 ? Grabbed : Hover;
        if (active >= 0)
        {
            var segments = _gizmo.GetSegmentDataByViewport(viewport);
            var color = double4.Lerp(segments[active].Color, VehicleEditor.GIZMO_HIGHLIGHT, .5);
            segments[active].Color = color;
            if (Tool == Tool.Rotate) segments[active + 3].Color = color;
        }
        return Grabbed < 0 || ImGui.IsMouseDown(ImGuiMouseButton.Left);
    }

    private void Begin(Gate gate, int index, Camera camera, float2 mouse, double3 hit)
    {
        _start = _mount.Local;
        Grabbed = index;
        _press = mouse;
        _centre = gate.Center;
        _axis = gate.Axis(index);

        var along = Tool == Tool.Rotate ? double3.Cross(_axis, hit - _centre) : _axis;
        // Use a short chord for perspective projection. Lock its direction for
        // this drag so movement on a vehicle does not feed back into the edit.
        var origin = Tool == Tool.Rotate ? hit : _centre;
        var screen = camera.EgoToScreen(origin + along * .01) - camera.EgoToScreen(origin);
        _direction = screen.Length() > .001 ? screen / screen.Length() : new float2(0, -1);
        _pixelsPerMetre = Math.Max(12, screen.Length() * 100);
    }

    private double3? Radial(Camera camera, float2 mouse)
    {
        var ray = camera.ScreenToEgoRay(mouse);
        double dot = double3.Dot(ray.Direction, _axis);
        if (Math.Abs(dot) < .04) return null;
        double t = double3.Dot(_centre - ray.Origin, _axis) / dot;
        var radius = ray.Origin + ray.Direction * t - _centre;
        return t > 0 && radius.LengthSquared() > 1e-10 ? radius : null;
    }
}
