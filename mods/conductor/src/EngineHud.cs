using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;

namespace MeowSci.Conductor;

internal sealed class EngineHud
{
    internal static readonly ImColor8 Ink = new(250,252,255,255), Muted = new(203,215,225,255),
        Teal = new(99,233,209,255), Gold = new(255,210,90,255), Dim = new(162,172,181,165),
        Tile = new(255,255,255,24), Track = new(228,236,244,62);
    private static readonly ImColor8 Panel = new(3,7,11,206);
    internal int Hovered = -1, Locked = -1;
    internal bool Arrow;
    internal float2[] Labels = [], Checks = [], Sliders = [];
    internal float SliderWidth;
    private const float Pitch = 2.78f;
    private float2 _row;
    private Vehicle? _previous;
    private float2? _place;
    private float2 _grab;

    internal static void Text(ImDrawListPtr d, float2 center, float size, ImColor8 color, ImString text, float width)
    {
        var font = ImGui.GetFont();
        float w = font.CalcTextSizeA(size, float.MaxValue, 0, text).X;
        if (w > width) size *= width/w;
        d.AddText(font, size, center - font.CalcTextSizeA(size, float.MaxValue, 0, text)*.5f, color, text);
    }

    internal bool Draw(Vehicle v, bool interactive)
    {
        var list = v.Parts.Modules.Get<EngineController>();
        var view = ImGui.GetMainViewport();
        float em = Math.Min(ImGui.GetFontSize(), view.WorkSize.X/78);
        if (em < 1 || view.WorkSize.Y < em*6) return true;
        int count = list.Length;
        if (Labels.Length != count)
        {
            Labels = new float2[count];
            Checks = new float2[count];
            Sliders = new float2[count];
        }
        Hovered = Locked = -1;
        Arrow = false;
        float rows = count == 0 ? 2 : Math.Min(Math.Max(count, 4)*Pitch, Math.Max(Pitch,view.WorkSize.Y/em*.78f - 3));
        var size = new float2(30, rows+2.9f)*em;
        var room = view.WorkSize-size;
        var desired = _place ?? new float2(room.X-.8f*em, room.Y*.53f);
        ImGui.SetNextWindowPos(view.WorkPos + new float2(Math.Clamp(desired.X,0,room.X), Math.Clamp(desired.Y,0,room.Y)));
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f*em);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.5f*em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
        bool shown = ImGui.Begin("##ConductorEngines"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove);
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(3);
        try
        {
            if (!shown) return true;
            var d = ImGui.GetWindowDrawList();
            var pos = ImGui.GetWindowPos();
            float2 At(float x, float y) => pos + new float2(x,y)*em;
            ImGui.SetCursorScreenPos(At(.35f,.15f));
            ImGui.InvisibleButton("move"u8, new float2(27.4f,1.8f)*em);
            if (interactive && ImGui.IsItemActivated()) _grab = ImGui.GetMousePos()-pos;
            if (interactive && ImGui.IsItemActive()) _place = ImGui.GetMousePos()-_grab-view.WorkPos;
            int active = 0;
            foreach (var e in list) if (e.IsActive) active++;
            Text(d, At(3.1f,1.15f), 1.19f*em, Ink, "ENGINES"u8, 5*em);
            Text(d, At(8.5f,1.15f), .98f*em, Teal, $"{active}/{count} active", 5.4f*em);
            Text(d, At(14.6f,1.15f), 1.02f*em, Muted, v.Id, 6*em);
            if (count > 0) Text(d, At(22.7f,1.15f), .96f*em, Muted, "THRUST LIMIT"u8, 8*em);
            ImGui.SetCursorScreenPos(At(27.85f,.34f));
            if (ImGui.InvisibleButton("close"u8, new float2(1.64f*em)) && interactive) return false;
            var x = At(28.67f,1.16f);
            bool hot = ImGui.IsItemHovered();
            d.AddCircleFilled(x, .68f*em, hot ? Track : Tile);
            for (int i = -1; i <= 1; i += 2)
            {
                var offset = new float2(.26f,.26f*i)*em;
                d.AddLine(x-offset, x+offset, Ink, .1f*em);
            }
            d.AddLine(At(.6f,2.04f), At(29.4f,2.04f), Track);
            if (count == 0)
            {
                Text(d, At(15,3.35f), em, Muted, "No engines on this vehicle"u8, 26*em);
                return true;
            }

            ImGui.SetCursorScreenPos(At(6.9f,2.36f));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(0));
            bool visible = ImGui.BeginChild("rows"u8, new float2(22.6f,rows)*em,
                ImGuiChildFlags.None, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove);
            try
            {
                if (visible)
                {
                    if (_previous != v) ImGui.SetScrollY(0);
                    _previous = v;
                    var first = ImGui.GetCursorScreenPos();
                    float width = ImGui.GetContentRegionAvail().X;
                    for (int i = 0; i < count; ++i)
                    {
                        var a = first + new float2(0, i*Pitch*em);
                        ImGui.SetCursorScreenPos(a);
                        var tile = new float2(width, (Pitch-.18f)*em);
                        if (ImGui.IsRectVisible(tile))
                            Row(v, list[i], i, a, tile, em, interactive, view.Pos);
                        else Labels[i] = Checks[i] = Sliders[i] = default;
                        ImGui.SetCursorScreenPos(a);
                        ImGui.Dummy(new float2(width, Pitch*em));
                    }
                }
            }
            finally
            {
                ImGui.EndChild();
                ImGui.PopStyleVar();
            }

            Schematic.Draw(d, v, list, At(.55f,2.36f), new float2(6,rows-.18f)*em, em, Hovered);
            if (Hovered >= 0)
                Arrow = Schematic.Point(v, list[Hovered], _row, pos, size, em);
            return true;
        }
        finally { ImGui.End(); }
    }

    private void Row(Vehicle v, EngineController e, int i, float2 at, float2 size, float em, bool interactive, float2 origin)
    {
        var d = ImGui.GetWindowDrawList();
        bool staged = EngineControls.Staged(v,e);
        bool enabled = staged && v.IsControllable;
        bool over = interactive && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, at+size);
        bool hover = over && enabled;
        var mid = at + new float2(0,size.Y*.5f);
        var box = mid + new float2(1.05f*em,0);
        var left = new float2(MathF.Round(mid.X+11.4f*em),mid.Y);
        var right = left + new float2(2*MathF.Round((size.X-14.9f*em)/2),0);
        var label = mid + new float2(6.2f*em,0);
        Labels[i] = label-origin;
        Checks[i] = box-origin;
        Sliders[i] = left-origin;
        SliderWidth = right.X-left.X;
        if (over && !enabled)
        {
            Locked = i;
            if (!staged) ImGui.SetTooltip("Not yet staged"u8);
            else ImGui.SetTooltip("Full vehicle control required"u8);
        }
        // Disabled rows submit no clickable widgets, including the label and the slider track.
        if (interactive && enabled)
        {
            ImGui.PushID((nint)e.InstanceId);
            if (ImGui.InvisibleButton("active"u8, new float2(10.8f*em, size.Y))) EngineControls.Toggle(v,e);
            ImGui.SetCursorScreenPos(at + new float2(10.8f*em,0));
            ImGui.InvisibleButton("limit"u8, new float2(size.X-10.8f*em, size.Y));
            if (ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                hover = true;
                int percent = (int)MathF.Round(100*(ImGui.GetMousePos().X-left.X)/SliderWidth);
                if (percent != EngineControls.Percent(e)) EngineControls.SetLimit(v,e,percent);
            }
            ImGui.PopID();
        }
        d.AddRectFilled(at, at+size, hover ? new ImColor8(255,255,255,48) : Tile, .2f*em);
        if (hover)
        {
            Hovered = i;
            _row = mid;
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            d.AddRect(at, at+size, Ink, .2f*em, ImDrawFlags.None, Math.Max(1,.075f*em));
        }
        var fg = enabled ? Ink : Dim;
        var accent = enabled ? e.IsActive ? Teal : Gold : Dim;
        var half = new float2(.51f*em);
        d.AddRect(box-half, box+half, accent, .14f*em, ImDrawFlags.None, .09f*em);
        if (e.IsActive)
        {
            var corner = box + new float2(-.07f,.22f)*em;
            d.AddLine(box-new float2(.32f,.03f)*em, corner, accent, .14f*em);
            d.AddLine(corner, box+new float2(.34f,-.26f)*em, accent, .14f*em);
        }
        Text(d, label-new float2(0,.51f*em), 1.13f*em, fg, e.TemplateId, 8.2f*em);
        Text(d, label+new float2(0,.57f*em), .92f*em, enabled ? Muted : Dim,
            $"#{i+1:00}   Stage {e.Sequence}", 8*em);
        int limit = EngineControls.Percent(e);
        var handle = left+(right-left)*(limit/100f);
        d.AddLine(left,right,Track,.26f*em);
        if (limit > 0) d.AddLine(left,handle,accent,.26f*em);
        d.AddCircleFilled(handle,.35f*em,fg);
        Text(d, right+new float2(1.95f*em,0), 1.04f*em, fg, $"{limit}%", 2.72f*em);
    }
}
