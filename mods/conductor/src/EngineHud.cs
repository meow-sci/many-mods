using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;

using static MeowSci.Conductor.HudStyle;

namespace MeowSci.Conductor;

internal sealed class EngineHud : VehicleHud<EngineController>
{
    private float _master;
    protected override bool Active(EngineController e) => e.IsActive;
    protected override void Reset(Vehicle v, EngineController e) => EngineControls.Reset(v,e);

    internal static int Percent(float value) => (int)MathF.Round(value * 100);

    protected override void DrawMaster(ImDrawListPtr d, Vehicle v, float2 at, float height, float em, float2 viewport, bool interactive)
    {
        bool auto = EngineControls.Automatic(v);
        bool enabled = EngineControls.CanSetMaster(v);
        float minimum = v.GetMinThrottle();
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
                    else ImGui.SetTooltip($"Vehicle throttle {Percent(minimum)}–100%%. Scroll for 1%% steps.");
                }
            }
            else if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at,at+size))
            {
                if (auto) ImGui.SetTooltip("Automatic burn. Showing planned throttle."u8);
                else if (!v.IsControllable) ImGui.SetTooltip("Full vehicle control required"u8);
                else ImGui.SetTooltip("Throttle locked during time warp"u8);
            }
        }
        float value = _master = EngineControls.Master(v);
        var color = enabled ? Teal : Dim;
        d.AddRectFilled(at,at+size,hot ? Track : Tile,.2f*em);
        Text(d,new float2(x,at.Y+.85f*em),.92f*em,enabled ? Ink : Dim,auto ? "AUTO"u8 : "MASTER"u8,3.25f*em);
        Text(d,new float2(x,at.Y+height-.88f*em),1.14f*em,color,$"{Percent(value)}%",3.3f*em);
        if (bottom <= top) return;
        float y = bottom-value*(bottom-top);
        float low = bottom-minimum*(bottom-top);
        float w = .15f*em;
        d.AddRectFilled(new float2(x-w,top),new float2(x+w,bottom),Tile,2);
        d.AddRectFilled(new float2(x-w,top),new float2(x+w,low),Track,2);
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

    protected override void Row(ImDrawListPtr d, Vehicle v, EngineController e, int i, float2 at, float2 size,
        float em, bool interactive, bool canHover, bool control)
    {
        float master = _master;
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
            RowCenter = mid;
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
