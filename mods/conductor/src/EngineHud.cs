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
    private readonly Schematic _schematic = new();
    private float2 _firstRow;
    private float _em;
    private int _firstVisible, _endVisible;
    internal float SliderWidth { get; private set; }
    internal (float Label, float Y, float Check, float Left) Target(int i)
    {
        if (i < _firstVisible || i >= _endVisible) return default;
        return (_firstRow.X + 6.2f*_em, _firstRow.Y + (i*Pitch + (Pitch-.18f)*.5f)*_em,
            _firstRow.X + 1.05f*_em, MathF.Round(_firstRow.X + 11.4f*_em));
    }
    private const float Pitch = 2.78f;
    private float2 _row;
    private Vehicle? _previous;
    internal readonly HudHandles Handles = new();

    internal static void Text(ImDrawListPtr d, float2 center, float size, ImColor8 color, ImString text, float width)
    {
        var font = ImGui.GetFont();
        var extent = font.CalcTextSizeA(size, float.MaxValue, 0, text);
        if (extent.X > width)
        {
            size *= width/extent.X;
            extent = font.CalcTextSizeA(size, float.MaxValue, 0, text);
        }
        d.AddText(font, size, center - extent*.5f, color, text);
    }

    internal bool Draw(Vehicle v, bool interactive)
    {
        var list = v.Parts.Modules.Get<EngineController>();
        var view = ImGui.GetMainViewport();
        float em = Math.Min(Math.Min(ImGui.GetFontSize(), view.WorkSize.X/78) * Handles.Scale, view.WorkSize.Y/8);
        if (em < 1) return true;
        int count = list.Length;
        _endVisible = 0;
        Hovered = Locked = -1;
        Arrow = false;
        // Keep the resize target clear of the last slider and the child scrollbar.
        const float chrome = 3.5f;
        float rows = count == 0 ? 2 : Math.Min(Math.Max(count, 4)*Pitch, Math.Max(Pitch,view.WorkSize.Y/em*.78f - chrome));
        var size = new float2(MathF.Round(30*em), MathF.Round((rows+chrome)*em));
        ImGui.SetNextWindowPos(view.WorkPos + Handles.Position(view.WorkSize-size));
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
            Handles.Draw(d,view,em,interactive);
            int active = 0;
            foreach (var e in list) if (e.IsActive) active++;
            Text(d, At(4,1.15f), 1.19f*em, Ink, "ENGINES"u8, 4.9f*em);
            Text(d, At(9.5f,1.15f), .98f*em, Teal, $"{active}/{count} active", 5.4f*em);
            Text(d, At(15.5f,1.15f), 1.02f*em, Muted, v.Id, 5.8f*em);
            if (count > 0) Text(d, At(23,1.15f), .96f*em, Muted, "THRUST LIMIT"u8, 8*em);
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
                    _em = em;
                    _firstRow = first - view.Pos;
                    SliderWidth = 2*MathF.Round((width-14.9f*em)/2);
                    float pitch = Pitch*em, scroll = ImGui.GetScrollY();
                    _firstVisible = Math.Min(count,(int)(scroll/pitch));
                    _endVisible = Math.Min(count,(int)MathF.Ceiling((scroll+ImGui.GetWindowHeight())/pitch));
                    var tile = new float2(width, (Pitch-.18f)*em);
                    var rowDraw = ImGui.GetWindowDrawList();
                    bool canHover = interactive && ImGui.IsWindowHovered();
                    bool control = v.IsControllable;
                    for (int i = _firstVisible; i < _endVisible; ++i)
                    {
                        var a = first + new float2(0, i*pitch);
                        Row(rowDraw,v,list[i],i,a,tile,em,interactive,canHover,control);
                    }
                    // One spacer reserves the entire list. No ImGui calls for clipped rows.
                    ImGui.SetCursorScreenPos(first);
                    ImGui.Dummy(new float2(width, count*pitch));
                }
            }
            finally
            {
                ImGui.EndChild();
                ImGui.PopStyleVar();
            }

            _schematic.Draw(d, v, list, At(.55f,2.36f), new float2(6,rows-.18f)*em, em, Hovered);
            if (Hovered >= 0)
                Arrow = Schematic.Point(v, list[Hovered], _row, pos, size, em);
            return true;
        }
        finally { ImGui.End(); }
    }

    private void Row(ImDrawListPtr d, Vehicle v, EngineController e, int i, float2 at, float2 size,
        float em, bool interactive, bool canHover, bool control)
    {
        bool staged = EngineControls.Staged(v,e);
        bool enabled = staged && control;
        bool over = canHover && ImGui.IsMouseHoveringRect(at, at+size);
        bool hover = over && enabled;
        var mid = at + new float2(0,size.Y*.5f);
        var box = mid + new float2(1.05f*em,0);
        var left = new float2(MathF.Round(mid.X+11.4f*em),mid.Y);
        var right = left + new float2(SliderWidth,0);
        var label = mid + new float2(6.2f*em,0);
        if (over && !enabled)
        {
            Locked = i;
            if (!staged) ImGui.SetTooltip("Not yet staged"u8);
            else ImGui.SetTooltip("Full vehicle control required"u8);
        }
        // Disabled rows submit no clickable widgets, including the label and the slider track.
        if (interactive && enabled)
        {
            ImGui.SetCursorScreenPos(at);
            ImGui.PushID((nint)e.InstanceId);
            if (ImGui.InvisibleButton("active"u8, new float2(10.8f*em, size.Y))) EngineControls.Toggle(v,e);
            ImGui.SetCursorScreenPos(at + new float2(10.8f*em,0));
            ImGui.InvisibleButton("limit"u8, new float2(size.X-10.8f*em, size.Y));
            if (ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                hover = true;
                int percent = Math.Clamp((int)MathF.Round(100*(ImGui.GetMousePos().X-left.X)/SliderWidth),0,100);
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
