using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace OutOfOptions.Lifeline;

public sealed partial class Mod
{
    private static readonly Contacts Sight = new();
    private static readonly float2[] Centers = new float2[24];
    private static readonly float2[] Extents = new float2[Centers.Length];
    private static readonly int[] Numbers = new int[Centers.Length];
    private static int markerCount, obscured;
    private static float2 screenOrigin;
    private static readonly ImColor8 GreenFill = new(175,255,93,117), HoverFill = new(187,255,108,162);

    private static void WorldPicker()
    {
        using var zone = Lifelines.Rows.Cpu(5);
        markerCount = obscured = 0;
        var ship = selected!;
        if (sourceRail != null && sourceRail.Tree?.OwningVehicle != ship) sourceRail = null;
        bool pickingStart = ship is not KittenEva && sourceRail == null;
        var source = new Source(ship,sourceRail);
        Targets.Clear();
        if (pickingStart)
        {
            ImGui.TextColored(Gold,"Select a starting rail"u8);
            foreach (var rail in Lifelines.Rails(ship)) Targets.Add(new Anchor(ship,rail));
        }
        else
        {
            if (sourceRail != null && ImGui.SmallButton($"Change start   #{RailId(sourceRail)}"))
            { sourceRail = null; dragging = null; return; }
            if (sourceRail == null)
            {
                int used = Lifelines.Used(source);
                ImGui.TextColored(Mint,$"{used} / {Lifelines.Capacity} clips");
                ImGui.SameLine();
                ImGui.TextDisabled($"{Lifelines.InitialReach} m reach");
                if (used >= Lifelines.Capacity)
                {
                    ImGui.TextWrapped("Unclip a line to free a clip."u8);
                    dragging = null;
                    return;
                }
            }
            Lifelines.Nearby(source,Targets);
            if (Targets.Count != 0) Sight.PrepareSight(source);
        }

        var ui = ImGui.GetMainViewport();
        screenOrigin = ui.Pos;
        var camera = Program.MainViewport.GetCamera();
        var size = camera.FramebufferSize;
        var ratio = new float2(ui.Size.X/size.X,ui.Size.Y/size.Y);
        float em = ImGui.GetFontSize();
        var half = new float2(2.54f,.76f)*em;
        bool seen = false;
        Anchor? pressed = null;
        Vehicle? last = null;
        double4x4 matrix = default;
        foreach (var a in Targets)
        {
            if (markerCount >= Centers.Length) break;
            if (!pickingStart && Connected(source,a)) continue;
            if (last != a.Ship) { last = a.Ship; matrix = last.GetMatrixAsmb2Ego(camera); }
            var point = a.Point.Transform(matrix);
            if (!(double3.Dot(point,camera.GetForwardEcl()) > .01)) continue;
            var tip = ui.Pos + camera.EgoToScreen(point)*ratio;
            if (!(tip.X >= ui.WorkPos.X && tip.Y >= ui.WorkPos.Y &&
                tip.X <= ui.WorkPos.X+ui.WorkSize.X && tip.Y <= ui.WorkPos.Y+ui.WorkSize.Y)) continue;
            if (!pickingStart && !Sight.Visible(a)) { obscured++; continue; }
            if (!Locate(tip,half,em,ui,out var center)) continue;
            int id = markerCount++;
            Centers[id] = center;
            Numbers[id] = RailId(a.Rail);
            if (Marker(id,a,tip,center,half,em,ui)) pressed = a;
            if (dragging == a) seen = true;
        }
        Sight.Reset();
        if (pressed is { } hit)
        {
            feedback = null;
            if (pickingStart) { sourceRail = hit.Rail; page = 0; return; }
            dragging = hit;
            startX = ImGui.GetMousePos().X;
            seen = true;
        }
        if (dragging is { } railPick)
        {
            double distance = railPick.Delta(source).Length();
            float slack = Math.Clamp((ImGui.GetMousePos().X-startX)/40f,0,Lifelines.SlackLimit(distance));
            ImGui.TextColored(Gold,$"+{slack:F2} m   /   {distance+slack:F2} m total");
            if (!seen || ImGui.IsMouseDown(ImGuiMouseButton.Right)) dragging = null;
            else if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            {
                if (!Lifelines.Throw(source,railPick,slack)) feedback = Failure(source);
                dragging = null;
            }
            else if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) dragging = null;
        }
        else if (feedback != null) ImGui.TextWrapped(feedback);
        else if (markerCount == 0)
            ImGui.TextWrapped(Targets.Count == 0 ? "No anchors within reach."u8 :
                "No free rails in sight. Rotate the camera or use Map."u8);
        else if (!pickingStart) ImGui.TextDisabled("Click to clip. Drag for slack."u8);
    }

    private static bool Connected(Source source,Anchor a)
    {
        foreach (var l in Lifelines.Lines)
            if ((l.Source == source && l.Anchor == a) ||
                (l.Anchor.Rail == source.Rail && l.Source.Rail == a.Rail)) return true;
        return false;
    }

    // Keep the tag horizontal whenever possible. Fan out labels at the same
    // projected pin without rotating the type upside down or adding leaders.
    private static readonly float2[] Directions = [
        new(1,0),new(.8660254f,-.5f),new(.8660254f,.5f),new(.5f,-.8660254f),new(.5f,.8660254f)
    ];

    private static bool Locate(float2 tip,float2 half,float em,ImGuiViewportPtr ui,out float2 center)
    {
        float sign = tip.X < ui.Pos.X+ui.Size.X*.5f ? -1 : 1;
        for (int n = 0; n < 20; n++)
        {
            var axis = Directions[n/2%Directions.Length];
            axis.X *= n%2 == 0 ? sign : -sign;
            center = tip+axis*(half.X+half.Y+em*(n<10 ? .32f : 1.9f));
            float y = Math.Abs(axis.Y), x = Math.Abs(axis.X);
            var bounds = new float2(x*(half.X+half.Y)+y*half.Y,y*(half.X+half.Y)+x*half.Y);
            var lo = center-bounds;
            var hi = center+bounds;
            var end = ui.WorkPos+ui.WorkSize;
            if (lo.X < ui.WorkPos.X || lo.Y < ui.WorkPos.Y || hi.X > end.X || hi.Y > end.Y) continue;
            if (hi.X > panel.X && hi.Y > panel.Y && lo.X < panel.X+panelSize.X && lo.Y < panel.Y+panelSize.Y) continue;
            bool taken = false;
            for (int j = 0; j < markerCount; ++j)
            {
                var d = Centers[j]-center;
                var sum = Extents[j]+bounds;
                if (Math.Abs(d.X)<sum.X+1 && Math.Abs(d.Y)<sum.Y+1) { taken = true; break; }
            }
            if (taken) continue;
            Extents[markerCount] = bounds;
            return true;
        }
        center = default;
        return false;
    }

    private static bool Marker(int id,Anchor a,float2 tip,float2 center,float2 half,float em,ImGuiViewportPtr ui)
    {
        var axis = (center-tip)/(center-tip).Length();
        var side = new float2(-axis.Y,axis.X);
        var front = center-axis*half.X;
        var back = center+axis*half.X;
        var h = side*half.Y;
        // The point extends by the half-height, giving two 45 degree edges.
        Span<float2> tag = stackalloc float2[5] { front-axis*half.Y,front-h,back-h,back+h,front+h };
        var delta = ImGui.GetMousePos()-center;
        float x = float2.Dot(delta,axis), y = Math.Abs(float2.Dot(delta,side));
        bool inside = y <= half.Y && x <= half.X && x >= -half.X-half.Y+y;
        var extent = Extents[id]+new float2(2);
        ImGui.SetNextWindowPos(center-extent);
        ImGui.SetNextWindowSize(2*extent);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize,new float2(1));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,new float2(0));
        bool open = ImGui.Begin($"##LifelineTag{id}",Overlay|ImGuiWindowFlags.NoBackground|ImGuiWindowFlags.NoScrollbar);
        ImGui.PopStyleVar(2);
        try
        {
            if (!open) return false;
            ImGui.InvisibleButton("##pin"u8,2*extent);
            bool active = inside && ImGui.IsItemActivated();
            bool hot = (inside && ImGui.IsItemHovered()) || dragging == a;
            if (hot)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.SetItemTooltip($"{a.Ship.Id}   /   Anchor {Numbers[id]:00}   /   {Size(a.Rail)}");
            }
            var d = ImGui.GetWindowDrawList();
            d.AddConvexPolyFilled(tag,hot ? HoverFill : GreenFill);
            d.AddPolyline(tag,hot ? Ink : Lime,ImDrawFlags.Closed,Math.Max(1,em*.095f));
            var labelSize = ImGui.CalcTextSize($"{Numbers[id]:00} {Size(a.Rail)}");
            int start = d.VtxBuffer.Count;
            d.PushClipRectFullScreen();
            d.AddText(center-labelSize*.5f,new ImColor8(3,12,2),$"{Numbers[id]:00} {Size(a.Rail)}");
            d.PopClipRect();
            if (Math.Abs(axis.Y) > .001f)
            {
                float sign = axis.X > 0 ? 1 : -1;
                foreach (ref var vertex in d.VtxBuffer.Span[start..])
                {
                    var v = vertex.pos-center;
                    vertex.pos = center+(axis*v.X+side*v.Y)*sign;
                }
            }
            return active;
        }
        finally { ImGui.End(); }
    }
}
