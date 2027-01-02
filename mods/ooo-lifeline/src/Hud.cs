using System.Text.Json;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ModsMenu;
using MeowSci.ModData;
using StarMap.API;

namespace OutOfOptions.Lifeline;

public sealed partial class Mod
{
    private static bool quick, moving, sizing, movingIcon;
    private static float2 mapCenter, sliderCenter, unclipCenter, panel, panelSize, buttonCenter, gripCenter, resizeCenter, pressCorner;
    private static float pressScale, contentHeight;
    private static bool scrolling;
    private static readonly ImColor8 Glass = new(0,0,0,178), Dim = new(186,200,212,165),
        Ink = new(250,252,255), Lime = new(173,255,97), Accent = new(99,233,209);
    private const ImGuiWindowFlags Overlay = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize |
        ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private sealed class Placement
    {
        public float X { get; set; } = .09f;
        public float Y { get; set; } = .27f;
        public float Scale { get; set; } = 1;
        public float ButtonX { get; set; } = -1;
        public float ButtonY { get; set; } = -1;
        public bool Shortcut { get; set; } = true;
        public int InitialReach { get; set; } = Lifelines.DefaultReach;
        private static string PathName => ModDataDirectory.Open(KSA.Constants.DocumentsFolderPath,"ooo-lifeline").FilePath("hud.json");
        internal static void Load()
        {
            try
            {
                var path = PathName;
                if (File.Exists(path) && JsonSerializer.Deserialize<Placement>(File.ReadAllText(path)) is { } p)
                {
                    p.Scale = Math.Clamp(p.Scale,.6f,1.8f);
                    Lifelines.InitialReach = p.InitialReach;
                    layout = p;
                }
            }
            catch (Exception e) { Console.WriteLine($"Lifeline HUD defaults in use: {e.Message}"); }
        }
        internal void Save()
        {
            try
            {
                InitialReach = Lifelines.InitialReach;
                File.WriteAllBytes(PathName,JsonSerializer.SerializeToUtf8Bytes(this));
            }
            catch (Exception e) { Console.WriteLine($"Lifeline HUD layout not saved: {e.Message}"); }
        }
    }
    private static Placement layout = new();

    private static void Mode(bool world, bool tuning = false, bool mini = false)
    {
        settings = tuning;
        quick = world;
        compact = mini;
        dragging = null;
        feedback = null;
        markerCount = 0;
    }

    private static void MapToggle()
    {
        if (visible && (quick || settings || compact)) Mode(false);
        else Toggle();
    }

    private static void QuickToggle()
    {
        if (visible && quick) { Close(); return; }
        if (!visible) Open(Program.ControlledVehicle);
        Mode(true);
    }

    private static void Menu()
    {
        if (ImGui.MenuItem("Tether HUD"u8,selected:visible && !quick && !settings && !compact)) MapToggle();
        if (ImGui.MenuItem("Quick Connect"u8,selected:visible && quick)) QuickToggle();
        if (ImGui.MenuItem("Tuning"u8,selected:visible && settings))
        {
            if (visible && settings) Close();
            else { if (!visible) Open(Program.ControlledVehicle); Mode(false,true); }
        }
        ImGui.Separator();
        if (ImGui.MenuItem("Quick Connect HUD Toggle Button"u8,selected:layout.Shortcut))
        {
            layout.Shortcut = !layout.Shortcut;
            layout.Save();
        }
        if (ImGui.MenuItem("Reset HUD placement"u8))
        {
            layout = new() { Shortcut = layout.Shortcut };
            layout.Save();
        }
    }

    private static float2 Confine(float2 corner, float2 room) =>
        new(Math.Clamp(corner.X,0,Math.Max(0,room.X)),Math.Clamp(corner.Y,0,Math.Max(0,room.Y)));

    private static void Shortcut(ImGuiViewportPtr ui)
    {
        float font = ImGui.GetFontSize(), side = 1.72f*font;
        var size = new float2(2*side,side);
        var room = ui.WorkSize-size;
        var at = ui.WorkPos + Confine(layout.ButtonX < 0 ?
            ui.Pos-ui.WorkPos + new float2(ui.Size.X-size.X-Math.Max(10,.065f*ui.Size.X),50+2.5f*font) :
            room*new float2(layout.ButtonX,layout.ButtonY),room);
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,new float2(0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize,new float2(1));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize,0);
        bool open = ImGui.Begin("##LifelineShortcut"u8,Overlay|ImGuiWindowFlags.NoScrollbar|ImGuiWindowFlags.NoBackground);
        ImGui.PopStyleVar(3);
        try
        {
            if (!open) return;
            mapCenter = at+new float2(.5f*side)-ui.Pos;
            buttonCenter = mapCenter+new float2(side,0);
            var d = ImGui.GetWindowDrawList();
            Span<float2> icon = stackalloc float2[8];
            for (int i = 0; i < 2; i++)
            {
                bool world = i == 1;
                var start = at + new float2(side*i,0);
                ImGui.SetCursorScreenPos(start);
                bool click = ImGui.InvisibleButton(world ? "##connect"u8 : "##map"u8,new float2(side));
                if (ImGui.IsItemActivated()) { pressCorner = at-ui.WorkPos; movingIcon = false; }
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                {
                    movingIcon = true;
                    var local = Confine(pressCorner+ImGui.GetMouseDragDelta(),room);
                    layout.ButtonX = local.X/Math.Max(1,room.X);
                    layout.ButtonY = local.Y/Math.Max(1,room.Y);
                }
                if (click && !movingIcon)
                {
                    if (world) QuickToggle();
                    else MapToggle();
                }
                if (movingIcon && ImGui.IsItemDeactivated()) { movingIcon = false; layout.Save(); }
                bool hot = ImGui.IsItemHovered();
                bool active = visible && !settings && !compact && quick == world;
                var color = new ImColor8(255,255,255,(byte)(hot || active ? 255 : 194));
                var center = start+new float2(side*.5f);
                float2 P(float x,float y) => center+new float2(x,y)*font;
                float stroke = Math.Max(1.2f,font*.075f);
                if (world)
                {
                    icon[0] = P(-.5f,-.51f);
                    icon[1] = P(.53f,-.06f);
                    icon[2] = P(.17f,.08f);
                    icon[3] = P(.48f,.40f);
                    icon[4] = P(.32f,.56f);
                    icon[5] = P(.01f,.24f);
                    icon[6] = P(-.14f,.54f);
                    d.AddPolyline(icon[..7],color,ImDrawFlags.Closed,stroke);
                }
                else
                {
                    icon[0] = P(-.54f,-.33f);
                    icon[1] = P(-.18f,-.5f);
                    icon[2] = P(.18f,-.33f);
                    icon[3] = P(.54f,-.5f);
                    icon[4] = P(.54f,.33f);
                    icon[5] = P(.18f,.5f);
                    icon[6] = P(-.18f,.33f);
                    icon[7] = P(-.54f,.5f);
                    d.AddPolyline(icon,color,ImDrawFlags.Closed,stroke);
                    d.AddLine(icon[1],icon[6],color,stroke);
                    d.AddLine(icon[2],icon[5],color,stroke);
                }
                if (hot)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    ImGui.SetItemTooltip(world ? "Quick Connect  /  Drag to move"u8 : "Tether map  /  Drag to move"u8);
                }
            }
        }
        finally { ImGui.End(); }
    }

    [StarMapAfterGui]
    public void Gui(double dt)
    {
        ModsMenu.EndFrame();
        if (!Program.DrawUI || !Program.IsLoaded || Program.EditorFlag || Program.IsModalOpen() ||
            Program.MainViewport.Mode == CameraMode.Map) return;
        var view = ImGui.GetMainViewport();
        if (layout.Shortcut) Shortcut(view);
        if (!visible) return;
        using var zone = Lifelines.Rows.Cpu(3);
        float baseSize = Math.Min(ImGui.GetFontSize(),Math.Max(14,view.WorkSize.X/70));
        float em = Math.Min(baseSize*layout.Scale,view.WorkSize.X/22);
        var style = ImGui.GetStyle();
        ImGui.PushFont(ImGui.GetFont(),em/(style.FontScaleMain*style.FontScaleDpi));
        float width = 20.6f*em;
        var room = view.WorkSize-new float2(width,Math.Max(panelSize.Y,em*5));
        var pos = new float2(layout.X,layout.Y)*room;
        ImGui.SetNextWindowPos(view.WorkPos+Confine(pos,room));
        // ImGui truncates auto-fit sizes. Fractional padding at a scaled
        // font size can leave a one-pixel scroll range on an otherwise full panel.
        float limit = MathF.Floor(view.WorkSize.Y*.86f);
        scrolling = contentHeight > limit;
        ImGui.SetNextWindowSize(new(width,Math.Min(limit,contentHeight > 0 ? contentHeight : 10*em)));
        ImGui.PushStyleColor(ImGuiCol.WindowBg,Glass);
        ImGui.PushStyleColor(ImGuiCol.Text,Ink);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled,new ImColor8(205,218,232));
        ImGui.PushStyleColor(ImGuiCol.Button,new ImColor8(255,255,255,27));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,new ImColor8(255,255,255,62));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,new ImColor8(99,233,209,85));
        ImGui.PushStyleColor(ImGuiCol.FrameBg,new ImColor8(205,232,247,34));
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered,new ImColor8(205,232,247,60));
        ImGui.PushStyleColor(ImGuiCol.SliderGrab,Accent);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive,Lime);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,new float2(.5f*em,.35f*em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize,0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding,.4f*em);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding,.21f*em);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding,new float2(.28f*em,.17f*em));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing,new float2(.29f*em,.25f*em));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing,new float2(.3f*em,.1f*em));
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize,.45f*em);
        bool show = ImGui.Begin("##LifelineHUD"u8,Overlay|(scrolling ? ImGuiWindowFlags.None : ImGuiWindowFlags.NoScrollbar|ImGuiWindowFlags.NoScrollWithMouse));
        try
        {
            if (!show) return;
            panel = ImGui.GetWindowPos();
            panelSize = ImGui.GetWindowSize();
            if (!Header(view,em)) return;
            if (settings) Tuning();
            else if (!compact) Picker();
            if (!settings) Connections();
            Resize(view,baseSize,em);
            contentHeight = MathF.Ceiling(ImGui.GetCursorPosY()-style.ItemSpacing.Y+style.WindowPadding.Y)+2;
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(8);
            ImGui.PopStyleColor(10);
            ImGui.PopFont();
        }
    }

    private static void Place(ImGuiViewportPtr view,float2 origin,float2 size)
    {
        var room = view.WorkSize-size;
        var offset = Confine(origin-view.WorkPos,room);
        layout.X = offset.X/Math.Max(1,room.X);
        layout.Y = offset.Y/Math.Max(1,room.Y);
    }

    private static bool Header(ImGuiViewportPtr view,float em)
    {
        var p = ImGui.GetCursorScreenPos();
        gripCenter = p+new float2(.55f,.7f)*em-view.Pos;
        ImGui.InvisibleButton("##move"u8,new float2(9.4f,1.4f)*em);
        bool hot = ImGui.IsItemHovered() || ImGui.IsItemActive();
        if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        if (ImGui.IsItemActivated()) { moving = true; pressCorner = panel; }
        if (moving)
        {
            Place(view,pressCorner+ImGui.GetMouseDragDelta(),panelSize);
            if (!ImGui.IsItemActive()) { moving = false; layout.Save(); }
        }
        var d = ImGui.GetWindowDrawList();
        for (int i=0;i<6;i++)
            d.AddCircleFilled(p+new float2(.35f+i%2*.29f,.4f+i/2*.29f)*em,.075f*em,hot ? Ink : Dim);
        d.AddText(p+new float2(1.12f,.19f)*em,quick ? Lime : Accent,quick ? "QUICK CONNECT"u8 : "LIFELINE"u8);
        ImGui.SameLine();
        if (ImGui.Button(quick || settings || compact ? "Map"u8 : "Quick"u8)) Mode(!quick && !settings && !compact);
        ImGui.SameLine();
        if (ImGui.Button(quick || compact ? "Tune"u8 : "Mini"u8))
        {
            bool tune = quick || compact;
            Mode(false,tune,!tune);
        }
        ImGui.SameLine();
        if (ImGui.Button("X"u8)) { Close(); return false; }
        if (!quick && !settings && !compact)
        {
            if (ImGui.SmallButton("Tuning"u8)) Mode(false,true);
            ImGui.SameLine();
            ImGui.TextDisabled("Pick a tether point"u8);
        }
        return true;
    }

    private static void Resize(ImGuiViewportPtr view,float baseSize,float em)
    {
        var at = ImGui.GetCursorScreenPos();
        var corner = new float2(panel.X+panelSize.X-1.65f*em,at.Y);
        ImGui.SetCursorScreenPos(corner);
        resizeCenter = corner+new float2(.52f*em)-view.Pos;
        ImGui.InvisibleButton("##scale"u8,new float2(1.05f*em));
        bool hot = ImGui.IsItemHovered() || ImGui.IsItemActive();
        if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNWSE);
        if (ImGui.IsItemActivated()) { sizing = true; pressScale = layout.Scale; pressCorner = panel; }
        if (sizing)
        {
            var delta = ImGui.GetMouseDragDelta();
            var units = panelSize/em;
            float change = float2.Dot(delta,units)/(baseSize*float2.Dot(units,units));
            layout.Scale = Math.Clamp(pressScale+change,.6f,1.8f);
            Place(view,pressCorner,units*(baseSize*layout.Scale));
            if (!ImGui.IsItemActive()) { sizing = false; layout.Save(); }
        }
        if (hot && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) { layout.Scale = 1; layout.Save(); }
        ImGui.SetItemTooltip("Drag to scale. Right-click to reset."u8);
        for (int i=0;i<3;i++)
        {
            float t = .18f+i*.24f;
            ImGui.GetWindowDrawList().AddLine(corner+new float2(t,.92f)*em,corner+new float2(.92f,t)*em,
                hot ? Ink : Dim,Math.Max(1,.077f*em));
        }
    }

    private static void Connections()
    {
        if (compact && Lifelines.Lines.Count == 0) ImGui.TextDisabled("No lines deployed"u8);
        for (int i = Lifelines.Lines.Count-1; i >= 0; i--)
        {
            var line = Lifelines.Lines[i];
            if (quick && line.Source.Ship != selected && line.Anchor.Ship != selected) continue;
            ImGui.PushID(i);
            ImGui.Separator();
            int n = RailId(line.Anchor.Rail);
            // Format into ImGui's UTF-8 handler without allocating a suffix for each line.
            var from = line.Source.Ship.Id;
            var to = line.Anchor.Ship.Id;
            if (!line.Source.IsSpool) ImGui.TextWrapped($"{from} > {to}  #{n:00}");
            else if (line.Anchor.Rail == null) ImGui.TextWrapped($"{from} Spool #{RailId(line.Source.Rail)} > {to} EVA");
            else ImGui.TextWrapped($"{from} Spool #{RailId(line.Source.Rail)} > {to} #{n:00}");
            if (line.Waiting)
            {
                ImGui.TextColored(Gold,"Reeling in..."u8);
                ImGui.SameLine();
                if (ImGui.Button("Cancel"u8)) Lifelines.Unclip(i);
                ImGui.PopID();
                continue;
            }
            ImGui.SetNextItemWidth(ImGui.GetFontSize()*13.2f);
            sliderCenter = ImGui.GetCursorScreenPos()+new float2(6.6f,.65f)*ImGui.GetFontSize()-ImGui.GetMainViewport().Pos;
            if (ImGui.SliderFloat("##paid"u8,ref line.Target,.5f,line.MaxPaid,"%.2f m"u8,ImGuiSliderFlags.AlwaysClamp))
                line.Target = Math.Clamp(line.Target,.5f,line.MaxPaid);
            ImGui.SetItemTooltip("Target length. Shorten gradually to pull in."u8);
            ImGui.SameLine();
            unclipCenter = ImGui.GetCursorScreenPos()+new float2(1.7f,.65f)*ImGui.GetFontSize()-ImGui.GetMainViewport().Pos;
            if (ImGui.Button("Unclip"u8))
            {
                Lifelines.Unclip(i);
                ImGui.PopID();
                continue;
            }
            if (!line.Latched) ImGui.TextDisabled("Casting..."u8);
            else
            {
                float distance = line.Cable.Route.Distance;
                ImGui.TextColored(distance >= line.Length ? Gold : Mint,$"{distance:F2} / {line.Length:F2} m");
                ImGui.SameLine();
                if (line.Cable.Route.Blocked) ImGui.TextColored(Gold,"Obstructed"u8);
                else if (Math.Abs(line.Target-line.Length)>.001f) ImGui.TextDisabled("Reeling"u8);
                else if (line.Cable.Route.Wrapped > 0) ImGui.TextDisabled("Hull"u8);
            }
            ImGui.PopID();
        }
    }
}
