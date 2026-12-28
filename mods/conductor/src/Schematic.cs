using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;
using static MeowSci.Conductor.EngineHud;

namespace MeowSci.Conductor;

internal static class Schematic
{
    private static bool Valid(double3 lo, double3 hi) => lo.X <= hi.X && lo.Y <= hi.Y && lo.Z <= hi.Z &&
        double.IsFinite((hi.X-lo.X)+(hi.Y-lo.Y)+(hi.Z-lo.Z));

    private static double3 Center(EngineController engine)
    {
        var part = engine.Parent;
        var (lo,hi) = part.BoundingBoxVehicleAsmb;
        return Valid(lo,hi) && lo != hi ? (lo+hi)*.5 : part.PositionVehicleAsmb;
    }

    internal static void Draw(ImDrawListPtr d, Vehicle v, ReadOnlySpan<EngineController> engines,
        float2 at, float2 size, float em, int hovered)
    {
        // KSA's assembly X is fore/aft. A second projection separates engines at the same station.
        double3 lo = Center(engines[0]), hi = lo;
        foreach (var part in v.Parts.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            if (!Valid(a,b)) continue;
            lo = new(Math.Min(lo.X,a.X), Math.Min(lo.Y,a.Y), Math.Min(lo.Z,a.Z));
            hi = new(Math.Max(hi.X,b.X), Math.Max(hi.Y,b.Y), Math.Max(hi.Z,b.Z));
        }
        if (!Valid(lo,hi)) return;
        var span = hi-lo;
        var mid = (lo+hi)*.5;
        d.AddRectFilled(at, at+size, Tile, .2f*em);
        bool aft = size.Y >= 10*em;
        float height = size.Y-(aft ? 6*em : 0);
        double scale = Math.Min((height-em)/Math.Max(.01,span.X), (size.X-em)/Math.Max(.01,span.Z));
        var basePoint = at + new float2(size.X,height)*.5f;
        float2 Side(double3 p) => basePoint + new float2((float)((p.Z-mid.Z)*scale), (float)((mid.X-p.X)*scale));
        foreach (var part in v.Parts.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            if (!Valid(a,b)) continue;
            var min = new float2(Side(a).X,Side(b).Y);
            var max = new float2(Side(b).X,Side(a).Y);
            if (max.X-min.X < 1 || max.Y-min.Y < 1) continue;
            d.AddRectFilled(min,max,new ImColor8(185,207,223,45),.1f*em);
            d.AddRect(min,max,Track,.1f*em);
        }

        var hub = at + new float2(size.X*.5f,size.Y-3*em);
        double radius = .01;
        foreach (var e in engines)
        {
            var p = Center(e)-mid;
            radius = Math.Max(radius,Math.Sqrt(p.Z*p.Z+p.Y*p.Y));
        }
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
            var p = Center(e);
            var color = !EngineControls.Staged(v,e) ? Dim : e.IsActive ? Teal : Gold;
            void Mark(float2 point)
            {
                d.AddCircleFilled(point,.32f*em,new ImColor8(10,17,23,255));
                d.AddCircleFilled(point,.24f*em,color);
                if (i == hovered) d.AddCircle(point,.43f*em,Ink,24,.105f*em);
            }
            Mark(Side(p));
            if (aft) Mark(hub + new float2((float)((p.Z-mid.Z)/radius), (float)((mid.Y-p.Y)/radius))*(1.98f*em));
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
