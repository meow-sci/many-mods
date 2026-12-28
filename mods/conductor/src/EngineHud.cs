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
    internal float2 MasterTop, MasterBottom, ResetAll;
    internal float ResetOffset => 4.92f*_em;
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
        var size = new float2(MathF.Round(37*em), MathF.Round((rows+chrome)*em));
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
            if (count > 0)
            {
                Text(d, At(23,1.15f), .96f*em, Muted, "THRUST LIMIT"u8, 7*em);
                var reset = At(27.35f,.39f);
                var hit = new float2(6.9f,1.52f)*em;
                ResetAll = reset + hit*.5f - view.Pos;
                bool over = false;
                if (interactive && v.IsControllable)
                {
                    ImGui.SetCursorScreenPos(reset);
                    if (ImGui.InvisibleButton("resetAll"u8, hit))
                        foreach (var e in list) EngineControls.Reset(v,e);
                    over = ImGui.IsItemHovered();
                    if (over)
                    {
                        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                        ImGui.SetTooltip("Link all staged engines to the vehicle throttle"u8);
                    }
                }
                d.AddRectFilled(reset,reset+hit,over ? Track : Tile,.2f*em);
                Text(d, reset+hit*.5f,.91f*em,v.IsControllable ? Ink : Dim,"Reset all limits"u8,6.4f*em);
            }
            ImGui.SetCursorScreenPos(At(34.85f,.34f));
            if (ImGui.InvisibleButton("close"u8, new float2(1.64f*em)) && interactive) return false;
            var x = At(35.67f,1.16f);
            bool hot = ImGui.IsItemHovered();
            d.AddCircleFilled(x, .68f*em, hot ? Track : Tile);
            for (int i = -1; i <= 1; i += 2)
            {
                var offset = new float2(.26f,.26f*i)*em;
                d.AddLine(x-offset, x+offset, Ink, .1f*em);
            }
            d.AddLine(At(.6f,2.04f), At(36.4f,2.04f), Track);
            if (count == 0)
            {
                Text(d, At(18.5f,3.35f), em, Muted, "No engines on this vehicle"u8, 26*em);
                return true;
            }

            DrawMaster(d, v, At(.55f,2.36f), (rows-.18f)*em, em, view.Pos, interactive);
            float master = EngineControls.Master(v);
            ImGui.SetCursorScreenPos(At(10.9f,2.36f));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(0));
            bool visible = ImGui.BeginChild("rows"u8, new float2(25.6f,rows)*em,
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
                    SliderWidth = 2*MathF.Round((width-17.9f*em)/2);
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
                        Row(rowDraw,v,list[i],i,a,tile,em,interactive,canHover,control,master);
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

            _schematic.Draw(d, v, list, At(4.55f,2.36f), new float2(6,rows-.18f)*em, em, Hovered);
            if (Hovered >= 0)
                Arrow = Schematic.Point(v, list[Hovered], _row, pos, size, em);
            return true;
        }
        finally { ImGui.End(); }
    }

    internal static int Percent(float value) => (int)MathF.Round(value * 100);

    private void DrawMaster(ImDrawListPtr d, Vehicle v, float2 at, float height, float em, float2 viewport, bool interactive)
    {
        bool auto = EngineControls.Automatic(v);
        bool enabled = EngineControls.CanSetMaster(v);
        float minimum = v.GetMinThrottle(), maximum = EngineControls.Maximum(v);
        var size = new float2(3.65f*em,height);
        float x = at.X + size.X*.5f;
        float top = MathF.Round(at.Y+1.91f*em), bottom = MathF.Round(at.Y+height-1.91f*em);
        MasterTop = new float2(x,top)-viewport;
        MasterBottom = new float2(x,bottom)-viewport;
        bool hot = false;
        if (interactive && bottom > top)
        {
            if (enabled)
            {
                ImGui.SetCursorScreenPos(new float2(at.X, top-.44f*em));
                ImGui.InvisibleButton("master"u8, new float2(size.X,bottom-top+.88f*em));
                bool held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
                hot = held || ImGui.IsItemHovered();
                if (hot)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    if (held)
                        EngineControls.SetMaster(v,MathF.Round(100*(bottom-ImGui.GetMousePos().Y)/(bottom-top))/100);
                    else if (ImGui.GetIO().MouseWheel != 0)
                        EngineControls.SetMaster(v,v.GetManualThrottle()+.01f*MathF.Sign(ImGui.GetIO().MouseWheel));
                    else ImGui.SetTooltip($"Vehicle throttle {Percent(minimum)}–{Percent(maximum)}%%. Scroll for 1%% steps.");
                }
            }
            else if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at,at+size))
            {
                if (auto) ImGui.SetTooltip("Automatic burn. Showing planned throttle."u8);
                else if (!v.IsControllable) ImGui.SetTooltip("Full vehicle control required"u8);
                else ImGui.SetTooltip("Throttle locked during time warp"u8);
            }
        }
        float value = EngineControls.Master(v);
        var color = enabled ? Teal : Dim;
        d.AddRectFilled(at,at+size,hot ? Track : Tile,.2f*em);
        Text(d,new float2(x,at.Y+.85f*em),.92f*em,enabled ? Ink : Dim,auto ? "AUTO"u8 : "MASTER"u8,3.25f*em);
        Text(d,new float2(x,at.Y+height-.88f*em),1.14f*em,color,$"{Percent(value)}%",3.3f*em);
        if (bottom <= top) return;
        float y = bottom-value*(bottom-top);
        float high = bottom-maximum*(bottom-top), low = bottom-minimum*(bottom-top);
        float w = .15f*em;
        d.AddRectFilled(new float2(x-w,top),new float2(x+w,bottom),Tile,2);
        d.AddRectFilled(new float2(x-w,high),new float2(x+w,low),Track,2);
        if (y < low) d.AddRectFilled(new float2(x-w,y),new float2(x+w,low),color,2);
        for (int i=0; i<=10; ++i)
        {
            float tick = bottom-i*.1f*(bottom-top);
            float length = i%5 == 0 ? .44f : .22f;
            d.AddLine(new float2(x-.85f*em,tick),new float2(x-(.85f+length)*em,tick),Track,Math.Max(1,.07f*em));
        }
        var half = new float2(.52f,.1f)*em;
        d.AddRectFilled(new float2(x,y)-half,new float2(x,y)+half,color,2);
    }

    private void Row(ImDrawListPtr d, Vehicle v, EngineController e, int i, float2 at, float2 size,
        float em, bool interactive, bool canHover, bool control, float master)
    {
        float cap = EngineControls.GetCap(e);
        bool resetHot = false;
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
            ImGui.InvisibleButton("limit"u8, new float2(size.X-13.8f*em, size.Y));
            bool held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            bool onTrack = ImGui.IsItemHovered();
            if (held)
            {
                hover = true;
                float request = MathF.Round(100*(ImGui.GetMousePos().X-left.X)/SliderWidth)/100;
                if (EngineRules.Cap(request,e.MinimumThrottle,master) != cap)
                {
                    EngineControls.SetLimit(v,e,request);
                    cap = EngineControls.GetCap(e);
                }
            }
            if (cap >= 0)
            {
                ImGui.SetCursorScreenPos(at + new float2(size.X-3*em,0));
                if (ImGui.InvisibleButton("link"u8, new float2(3*em,size.Y)) ||
                    (onTrack && ImGui.IsMouseClicked(ImGuiMouseButton.Right)))
                {
                    EngineControls.Reset(v,e);
                    cap = EngineRules.Linked;
                }
                resetHot = ImGui.IsItemHovered();
                if (resetHot) ImGui.SetTooltip("Link to vehicle throttle"u8);
                else if (onTrack && !held)
                    ImGui.SetTooltip($"Saved cap {Percent(cap)}%%. Right-click to link.");
            }
            else if (onTrack) ImGui.SetTooltip("Linked to vehicle throttle. Drag to set a cap."u8);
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
        float value = EngineRules.Effective(master,cap);
        bool linked = cap < 0;
        var color = !enabled ? Dim : linked ? Teal : Gold;
        var handle = left+(right-left)*value;
        var ceiling = left+(right-left)*master;
        d.AddLine(left,ceiling,Track,.26f*em);
        if (master < 1)
        {
            d.AddLine(ceiling,right,Tile,.26f*em);
            var tick = new float2(0,.39f*em);
            d.AddLine(ceiling-tick,ceiling+tick,enabled ? Muted : Dim,Math.Max(1,.07f*em));
        }
        if (value > 0) d.AddLine(left,handle,color,.26f*em);
        var halfLine = new float2(.10f,.48f)*em;
        d.AddRectFilled(handle-halfLine,handle+halfLine,color,.07f*em);
        var readout = right + new float2(1.95f*em,0);
        Text(d,readout,1.04f*em,fg,$"{Percent(value)}%",2.72f*em);
        var action = mid + new float2(size.X-1.58f*em,0);
        if (linked)
            Text(d,action,.85f*em,enabled ? Muted : Dim,"Linked"u8,2.65f*em);
        else
        {
            var pad = new float2(1.32f,.77f)*em;
            d.AddRectFilled(action-pad,action+pad,resetHot ? Track : Tile,.18f*em);
            Text(d,action,.88f*em,color,"Reset"u8,2.4f*em);
        }
    }
}
