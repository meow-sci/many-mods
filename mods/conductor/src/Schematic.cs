using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;
using static MeowSci.Conductor.EngineHud;

namespace MeowSci.Conductor;

internal sealed class Schematic
{
    private ModuleStateList? _states;
    private int _partCount, _engineCount, _boxCount;
    private float2 _size;
    private (float2 Min, float2 Max)[] _boxes = [];
    private (float2 Side, float2 Aft)[] _markers = [];

    private static bool Valid(double3 lo, double3 hi) => lo.X <= hi.X && lo.Y <= hi.Y && lo.Z <= hi.Z &&
        double.IsFinite((hi.X-lo.X)+(hi.Y-lo.Y)+(hi.Z-lo.Z));

    private static double3 Center(EngineController engine)
    {
        var part = engine.Parent;
        var (lo,hi) = part.BoundingBoxVehicleAsmb;
        return Valid(lo,hi) && lo != hi ? (lo+hi)*.5 : part.PositionVehicleAsmb;
    }

    // PartTree replaces States when it rebuilds the craft. Keep geometry panel-local so moving the
    // window or the camera needs no hull traversal. Use grow-only buffers during staging and resize.
    private void Project(PartTree tree, ReadOnlySpan<EngineController> engines, float2 size, float em, bool aft)
    {
        _states = tree.States;
        _partCount = tree.Count;
        _engineCount = engines.Length;
        _size = size;
        _boxCount = 0;
        if (_boxes.Length < tree.Count) Array.Resize(ref _boxes, tree.Count);
        if (_markers.Length < engines.Length) Array.Resize(ref _markers, engines.Length);
        // KSA's assembly X is fore/aft. A second projection separates engines at the same station.
        double3 lo = Center(engines[0]), hi = lo;
        foreach (var part in tree.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            if (!Valid(a,b)) continue;
            lo = new(Math.Min(lo.X,a.X), Math.Min(lo.Y,a.Y), Math.Min(lo.Z,a.Z));
            hi = new(Math.Max(hi.X,b.X), Math.Max(hi.Y,b.Y), Math.Max(hi.Z,b.Z));
        }
        if (!Valid(lo,hi)) { _engineCount = 0; return; }
        var span = hi-lo;
        var mid = (lo+hi)*.5;
        float height = size.Y-(aft ? 6*em : 0);
        double scale = Math.Min((height-em)/Math.Max(.01,span.X), (size.X-em)/Math.Max(.01,span.Z));
        var basePoint = new float2(size.X,height)*.5f;
        float2 Side(double3 p) => basePoint + new float2((float)((p.Z-mid.Z)*scale), (float)((mid.X-p.X)*scale));
        foreach (var part in tree.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            if (!Valid(a,b)) continue;
            var l = Side(a);
            var h = Side(b);
            var min = new float2(l.X,h.Y);
            var max = new float2(h.X,l.Y);
            if (max.X-min.X < 1 || max.Y-min.Y < 1) continue;
            _boxes[_boxCount++] = (min,max);
        }
        double radiusSquared = .0001;
        for (int i = 0; i < engines.Length; i++)
        {
            var center = Center(engines[i]);
            var p = center-mid;
            radiusSquared = Math.Max(radiusSquared,p.Z*p.Z+p.Y*p.Y);
            _markers[i] = (Side(center),new float2((float)p.Z,(float)-p.Y));
        }
        float aftScale = 1.98f*em/(float)Math.Sqrt(radiusSquared);
        for (int i = 0; i < engines.Length; i++) _markers[i].Aft *= aftScale;
    }

    internal void Draw(ImDrawListPtr d, Vehicle v, ReadOnlySpan<EngineController> engines,
        float2 at, float2 size, float em, int hovered)
    {
        bool aft = size.Y >= 10*em;
        var tree = v.Parts;
        if (_states != tree.States || _partCount != tree.Count || _engineCount != engines.Length || size != _size)
            Project(tree, engines, size, em, aft);
        if (_engineCount == 0) return;
        d.AddRectFilled(at, at+size, Tile, .2f*em);
        foreach (var box in _boxes.AsSpan(0,_boxCount))
        {
            d.AddRectFilled(at+box.Min,at+box.Max,new ImColor8(185,207,223,45),.1f*em);
            d.AddRect(at+box.Min,at+box.Max,Track,.1f*em);
        }
        var hub = at + new float2(size.X*.5f,size.Y-3*em);
        if (aft)
        {
            d.AddCircle(hub,2.56f*em,Track,48);
            d.AddLine(hub-new float2(2.55f*em,0),hub+new float2(2.55f*em,0),Track);
            d.AddLine(hub-new float2(0,2.55f*em),hub+new float2(0,2.55f*em),Track);
        }
        // Repaint the hovered marker last where projections coincide.
        for (int j = 0; j <= engines.Length; j++)
        {
            int i = j == engines.Length ? hovered : j;
            if (i < 0 || (i == hovered && j != engines.Length)) continue;
            var e = engines[i];
            var color = !EngineControls.Staged(v,e) ? Dim : e.IsActive ? Teal : Gold;
            void Mark(float2 point)
            {
                d.AddCircleFilled(point,.32f*em,new ImColor8(10,17,23,255));
                d.AddCircleFilled(point,.24f*em,color);
                if (i == hovered) d.AddCircle(point,.43f*em,Ink,24,.105f*em);
            }
            Mark(at + _markers[i].Side);
            if (aft) Mark(hub + _markers[i].Aft);
        }
    }

    internal static bool Point(Vehicle v, EngineController e, float2 row, float2 panel, float2 size, float em)
    {
        var camera = Program.MainViewport.GetCamera();
        var ui = ImGui.GetMainViewport();
        var ego = Center(e).Transform(v.GetMatrixAsmb2Ego(camera));
        var uv = camera.EgoToScreen(ego)/camera.ScreenSize;
        if (!(uv.X >= 0 && uv.X <= 1 && uv.Y >= 0 && uv.Y <= 1)) return false;
        var tip = ui.Pos + uv*ui.Size;
        var start = new float2(tip.X > panel.X+size.X*.5f ? panel.X+size.X : panel.X, row.Y);
        float distance = (tip-start).Length();
        if (distance < em) return false;
        var dir = (tip-start)/distance;
        var perp = new float2(-dir.Y,dir.X);
        var draw = ImGui.GetForegroundDrawList(ui);
        var red = new ImColor8(255,65,70,255);
        var outline = new ImColor8(20,5,10,210);
        var end = tip-dir*(.87f*em);
        draw.AddLine(start,end,outline,.26f*em);
        draw.AddLine(start,end,red,.135f*em);
        draw.AddTriangleFilled(tip+dir*(.12f*em),end+(perp*.5f-dir*.15f)*em,end-(perp*.5f+dir*.15f)*em,outline);
        draw.AddTriangleFilled(tip,end+perp*(.39f*em),end-perp*(.39f*em),red);
        return true;
    }
}
