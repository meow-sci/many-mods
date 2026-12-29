using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;
using static MeowSci.Conductor.HudStyle;

namespace MeowSci.Conductor;

internal sealed class Schematic
{
    private ModuleStateList? _states;
    private int _partCount, _markerCount, _boxCount;
    private float2 _size;
    private float2[] _tips = [];
    private (float2 Min, float2 Max)[] _boxes = [];
    private (float2 Side, float2 Aft)[] _markers = [];

    private static bool Valid(double3 lo, double3 hi) => lo.X <= hi.X && lo.Y <= hi.Y && lo.Z <= hi.Z &&
        double.IsFinite((hi.X-lo.X)+(hi.Y-lo.Y)+(hi.Z-lo.Z));

    private static double3 Center(ModuleBase module)
    {
        var part = module.Parent;
        if (module is LightModule light)
            return light.Template.Transform.PositionValue.Transform(part.MatrixAsmb2VehicleAsmb);
        var (lo,hi) = part.BoundingBoxVehicleAsmb;
        return Valid(lo,hi) && lo != hi ? (lo+hi)*.5 : part.PositionVehicleAsmb;
    }

    // PartTree replaces States when it rebuilds the craft. Keep geometry panel-local so moving the
    // window or the camera needs no hull traversal. Use grow-only buffers during staging and resize.
    private void Project<T>(PartTree tree, ReadOnlySpan<T> modules, float2 size, float em, bool aft) where T : ModuleBase
    {
        _states = tree.States;
        _partCount = tree.Count;
        _markerCount = modules.Length;
        _size = size;
        _boxCount = 0;
        if (_boxes.Length < tree.Count) Array.Resize(ref _boxes, tree.Count);
        if (_markers.Length < modules.Length)
        {
            Array.Resize(ref _markers, modules.Length);
            Array.Resize(ref _tips, modules.Length);
        }
        // KSA's assembly X is fore/aft. A second projection separates modules at the same station.
        double3 lo = Center(modules[0]), hi = lo;
        foreach (var part in tree.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            if (!Valid(a,b)) continue;
            lo = new(Math.Min(lo.X,a.X), Math.Min(lo.Y,a.Y), Math.Min(lo.Z,a.Z));
            hi = new(Math.Max(hi.X,b.X), Math.Max(hi.Y,b.Y), Math.Max(hi.Z,b.Z));
        }
        if (!Valid(lo,hi)) { _markerCount = 0; return; }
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
        for (int i = 0; i < modules.Length; i++)
        {
            var center = Center(modules[i]);
            var p = center-mid;
            radiusSquared = Math.Max(radiusSquared,p.Z*p.Z+p.Y*p.Y);
            _markers[i] = (Side(center),new float2((float)p.Z,(float)-p.Y));
        }
        float aftScale = 1.98f*em/(float)Math.Sqrt(radiusSquared);
        for (int i = 0; i < modules.Length; i++) _markers[i].Aft *= aftScale;
    }

    internal void Draw<T>(ImDrawListPtr d, Vehicle v, ReadOnlySpan<T> modules,
        float2 at, float2 size, float em, int hovered, int[]? groups) where T : ModuleBase
    {
        bool aft = size.Y >= 10*em;
        var tree = v.Parts;
        if (_states != tree.States || _partCount != tree.Count || _markerCount != modules.Length || size != _size)
            Project(tree, modules, size, em, aft);
        if (_markerCount == 0) return;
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
        // Repaint every location in the selected circuit above unselected markers.
        for (int pass=0; pass<(hovered >= 0 ? 2 : 1); pass++)
        for (int i=0; i<modules.Length; i++)
        {
            bool selected = (groups == null ? i : groups[i]) == hovered;
            if (selected != (pass == 1)) continue;
            ImColor8 color;
            if (modules[i] is LightModule light)
                color = LightControls.On(light) ? (ImColor8)new float4((float3)light.Template.ColorRgb,1) : Dim;
            else
            {
                var e = (EngineController)(ModuleBase)modules[i];
                color = !EngineControls.Staged(v,e) ? Dim : e.IsActive ? Teal : Gold;
            }
            void Mark(float2 point)
            {
                d.AddCircleFilled(point,.32f*em,new ImColor8(10,17,23,255));
                d.AddCircleFilled(point,.24f*em,color);
                if (selected) d.AddCircle(point,.43f*em,Ink,24,.105f*em);
            }
            Mark(at + _markers[i].Side);
            if (aft) Mark(hub + _markers[i].Aft);
        }
    }

    internal int Point<T>(Vehicle v, ReadOnlySpan<T> modules, int hovered, int[]? groups,
        float2 row, float2 panel, float2 size, float em) where T : ModuleBase
    {
        if (_markerCount == 0) return 0;
        var camera = Program.MainViewport.GetCamera();
        var ui = ImGui.GetMainViewport();
        var matrix = v.GetMatrixAsmb2Ego(camera);
        int count = 0;
        int first = groups == null ? hovered : 0, last = groups == null ? hovered+1 : modules.Length;
        for (int i=first; i<last; ++i)
        {
            if (groups != null && groups[i] != hovered) continue;
            var uv = camera.EgoToScreen(Center(modules[i]).Transform(matrix))/camera.ScreenSize;
            if (!(uv.X >= 0 && uv.X <= 1 && uv.Y >= 0 && uv.Y <= 1)) continue;
            var tip = ui.Pos + uv*ui.Size;
            // Sort just the visible tips top to bottom so neighboring leaders fan apart.
            int index = count++;
            while (index > 0 && _tips[index-1].Y > tip.Y)
            {
                _tips[index] = _tips[index-1];
                --index;
            }
            _tips[index] = tip;
        }
        var draw = ImGui.GetForegroundDrawList(ui);
        int drawn = 0;
        for (int i=0; i<count; ++i)
        {
            var tip = _tips[i];
            float lane = count == 1 ? 0 : 2f*i/(count-1)-1;
            var start = new float2(tip.X > panel.X+size.X*.5f ? panel.X+size.X : panel.X,row.Y+lane*.65f*em);
            if ((tip-start).Length() < em) continue;
            DrawArrow(draw,start,tip,lane,em);
            ++drawn;
        }
        return drawn;
    }

    private static void DrawArrow(ImDrawListPtr draw, float2 start, float2 tip, float lane, float em)
    {
        float distance = (tip-start).Length();
        var dir = (tip-start)/distance;
        var red = new ImColor8(255,65,70,255);
        var outline = new ImColor8(20,5,10,210);
        if (lane != 0 && distance > 4*em)
        {
            var normal = new float2(-dir.Y,dir.X);
            if (normal.Y < 0) normal = -normal;
            var bend = tip-dir*Math.Min(distance*.44f,3.1f*em)+normal*(lane*2.2f*em);
            draw.AddLine(start,bend,outline,.26f*em);
            draw.AddLine(start,bend,red,.135f*em);
            start = bend;
            dir = (tip-start)/(tip-start).Length();
        }
        var perp = new float2(-dir.Y,dir.X);
        var end = tip-dir*(.87f*em);
        draw.AddLine(start,end,outline,.26f*em);
        draw.AddLine(start,end,red,.135f*em);
        draw.AddTriangleFilled(tip+dir*(.12f*em),end+(perp*.5f-dir*.15f)*em,end-(perp*.5f+dir*.15f)*em,outline);
        draw.AddTriangleFilled(tip,end+perp*(.39f*em),end-perp*(.39f*em),red);
    }
}
