using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;

using static MeowSci.Conductor.HudStyle;

namespace MeowSci.Conductor;

internal static class HudStyle
{
    internal static readonly ImColor8 Ink = new(250,252,255,255), Muted = new(203,215,225,255),
        Teal = new(99,233,209,255), Gold = new(255,210,90,255), Dim = new(162,172,181,165),
        Tile = new(255,255,255,24), Track = new(228,236,244,62);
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
}

internal abstract class VehicleHud<T> where T : Module<T>, IDisposable
{
    private static readonly ImColor8 Panel = new(3,7,11,206);
    internal int Hovered = -1, Locked = -1;
    internal int ArrowCount;
    internal bool Arrow => ArrowCount > 0;
    private readonly Schematic _schematic = new();
    private float2 _firstRow;
    protected float Em;
    private int _firstVisible, _endVisible;
    internal float2 MasterTop, MasterBottom, ResetAll;
    internal float ResetOffset => 4.92f*Em;
    internal float SliderWidth { get; private set; }
    internal (float Label, float Y, float Check, float Left) Target(int i)
    {
        if (i < _firstVisible || i >= _endVisible) return default;
        return (_firstRow.X + 6.2f*Em, _firstRow.Y + (i*Pitch + (Pitch-.18f)*.5f)*Em,
            _firstRow.X + 1.05f*Em, MathF.Round(_firstRow.X + 11.4f*Em));
    }
    private const float Pitch = 2.78f;
    protected float2 RowCenter;
    private Vehicle? _previous;
    internal readonly HudHandles Handles = new(typeof(T) == typeof(LightModule));
    protected int[]? Groups;
    protected virtual int Prepare(Span<T> modules) => modules.Length;
    protected virtual int First(int row) => row;
    protected abstract bool Active(T module);
    protected abstract void Reset(Vehicle v,T module);
    protected virtual void ResetPanel(Vehicle v, Span<T> modules)
    {
        foreach (var module in modules) Reset(v,module);
    }
    protected abstract void DrawMaster(ImDrawListPtr d, Vehicle v, float2 at, float height, float em, float2 viewport, bool interactive);
    protected abstract void Row(ImDrawListPtr d, Vehicle v, T module, int i, float2 at, float2 size,
        float em, bool interactive, bool canHover, bool control);
    protected virtual void Popup(Vehicle v, float em, float2 viewport, bool interactive) { }
    private static bool Lights => typeof(T) == typeof(LightModule);

    internal bool Draw(Vehicle v, bool interactive)
    {
        var list = v.Parts.Modules.Get<T>();
        var view = ImGui.GetMainViewport();
        float em = Math.Min(Math.Min(ImGui.GetFontSize(), view.WorkSize.X/78) * Handles.Scale, view.WorkSize.Y/8);
        if (em < 1) return true;
        int count = Prepare(list);
        _endVisible = 0;
        Hovered = Locked = -1;
        ArrowCount = 0;
        // Keep the resize target clear of the last slider and the child scrollbar.
        const float chrome = 3.5f;
        // Limit only the viewport. The scroll area and master controls still cover every switch.
        int visibleRows = Lights ? Math.Min(count, 8) : count;
        float rows = count == 0 ? 2 : Math.Min(Math.Max(visibleRows, 4)*Pitch, Math.Max(Pitch,view.WorkSize.Y/em*.78f - chrome));
        float trim = Handles.Trim;
        float panelWidth = HudLayout.FullWidth - trim;
        var size = new float2(MathF.Round(panelWidth*em), MathF.Round((rows+chrome)*em));
        ImGui.SetNextWindowPos(view.WorkPos + Handles.Position(view.WorkSize-size));
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f*em);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.5f*em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
        bool shown = ImGui.Begin(Lights ? "##ConductorLights"u8 : "##ConductorEngines"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoScrollWithMouse |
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
            for (int i=0; i<count; i++) if (Active(list[First(i)])) active++;
            Text(d, At(4,1.15f), 1.19f*em, Ink, Lights ? "LIGHTS"u8 : "ENGINES"u8, 4.9f*em);
            Text(d, At(9.5f,1.15f), .98f*em, Teal, $"{active}/{count} active", 5.4f*em);
            Text(d, At(15.5f,1.15f), 1.02f*em, Muted, v.Id, 5.8f*em);
            if (count > 0)
            {
                Text(d, At(23-trim*.5f,1.15f), .96f*em, Muted,
                    Lights ? (trim > 2.5f ? "LEVEL"u8 : "BRIGHTNESS"u8) : (trim > 1.5f ? "LIMIT"u8 : "THRUST LIMIT"u8), (7.8f-trim)*em);
                var reset = At(27.35f-trim,.39f);
                var hit = new float2(6.9f,1.52f)*em;
                ResetAll = reset + hit*.5f - view.Pos;
                bool over = false;
                if (interactive && v.IsControllable)
                {
                    ImGui.SetCursorScreenPos(reset);
                    if (ImGui.InvisibleButton("resetAll"u8, hit)) ResetPanel(v,list);
                    over = ImGui.IsItemHovered();
                    if (over)
                    {
                        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                        ImGui.SetTooltip(Lights ? "Reset master to 100%%, link all lights and restore colors"u8 : "Link all staged engines to the vehicle throttle"u8);
                    }
                }
                d.AddRectFilled(reset,reset+hit,over ? Track : Tile,.2f*em);
                Text(d, reset+hit*.5f,.91f*em,v.IsControllable ? Ink : Dim,Lights ? "Reset all"u8 : "Reset all limits"u8,6.4f*em);
            }
            ImGui.SetCursorScreenPos(At(34.85f-trim,.34f));
            if (ImGui.InvisibleButton("close"u8, new float2(1.64f*em)) && interactive) return false;
            var x = At(35.67f-trim,1.16f);
            bool hot = ImGui.IsItemHovered();
            d.AddCircleFilled(x, .68f*em, hot ? Track : Tile);
            for (int i = -1; i <= 1; i += 2)
            {
                var offset = new float2(.26f,.26f*i)*em;
                d.AddLine(x-offset, x+offset, Ink, .1f*em);
            }
            d.AddLine(At(.6f,2.04f), At(36.4f-trim,2.04f), Track);
            if (count == 0)
            {
                Text(d, At(panelWidth*.5f,3.35f), em, Muted, Lights ? "No lights on this vehicle"u8 : "No engines on this vehicle"u8, 26*em);
                return true;
            }

            DrawMaster(d, v, At(.55f,2.36f), (rows-.18f)*em, em, view.Pos, interactive);
            Popup(v,em,view.Pos,interactive);
            ImGui.SetCursorScreenPos(At(10.9f,2.36f));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(0));
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, Math.Min(em, ImGui.GetStyle().ScrollbarSize));
            bool visible = ImGui.BeginChild("rows"u8, new float2(25.6f-trim,rows)*em,
                ImGuiChildFlags.None, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove);
            try
            {
                if (visible)
                {
                    if (_previous != v) ImGui.SetScrollY(0);
                    _previous = v;
                    var first = ImGui.GetCursorScreenPos();
                    float width = ImGui.GetContentRegionAvail().X;
                    Em = em;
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
                        Row(rowDraw,v,list[First(i)],i,a,tile,em,interactive,canHover,control);
                    }
                    // One spacer reserves the entire list. No ImGui calls for clipped rows.
                    ImGui.SetCursorScreenPos(first);
                    ImGui.Dummy(new float2(width, count*pitch - .18f*em));
                }
            }
            finally
            {
                ImGui.EndChild();
                ImGui.PopStyleVar(2);
            }

            _schematic.Draw<T>(d, v, list, At(4.55f,2.36f), new float2(6,rows-.18f)*em, em, Hovered, Groups);
            if (Hovered >= 0)
                ArrowCount = _schematic.Point<T>(v,list,Hovered,Groups,RowCenter,pos,size,em);
            return true;
        }
        finally { ImGui.End(); }
    }
}
