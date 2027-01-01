using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.KsaAbstractions;
using StarMap.API;
using StarMap.API.Services;

namespace OutOfOptions.Lifeline;

[StarMapMod]
public sealed partial class Mod(IModMenuService menu)
{
    private readonly Harmony harmony = new("MeowSci.OutOfLifeline");
    private IDisposable? item;
    private static bool settings;
    private static Vehicle? selected, target;
    private static Part? sourceRail;
    private static bool visible, compact;
    private static readonly List<Vehicle> Ships = [];
    private static readonly List<Anchor> Visible = [];
    private static int page;
    private static string? feedback;
    private static readonly List<Anchor> Search = [];
    private static readonly List<Anchor> Targets = [];
    private static Anchor? dragging;
    private static float startX, extra;
    private static bool side, add;
    public bool ImmediateUnload => false;

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            Draw.Material = ModLibrary.Get<PbrMaterialReference>("OL_MetalAndSleeve");
            harmony.PatchAll(typeof(Lifelines).Assembly);
            harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle),typeof(Vehicle)]),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Details)));
            HotkeyGuard.Patch(harmony);
            item = menu.AddModMenuItem("Out of Lifeline", Toggle);
            Lifelines.Rows.Register();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Out of Lifeline failed to start: {e}");
            Unload();
        }
    }

    [StarMapUnload]
    public void Unload()
    {
        HotkeyGuard.Unpatch(harmony);
        harmony.UnpatchAll(harmony.Id);
        Lifelines.Rows.Unregister();
        item?.Dispose();
        Draw.Material = null;
        Lifelines.Clear();
        Close();
        Search.Clear();
    }


    private static void Toggle()
    {
        if (visible) Close();
        else Open(Program.ControlledVehicle);
    }

    private static void Close()
    {
        visible = false;
        selected = target = null;
        sourceRail = null;
        dragging = null;
        Targets.Clear();
        Ships.Clear();
        Visible.Clear();
        feedback = null;
        extra = 0;
        page = 0;
        settings = add = false;
    }

    internal static void Open(Vehicle? source)
    {
        Close();
        visible = true;
        compact = false;
        selected = source;
    }

    private static void Details(Part __instance, Vehicle? vehicle, bool __result)
    {
        if (__result || vehicle is not KittenEva eva) return;
        Lifelines.Nearby(eva, Search);
        if (Search.Count == 0) return;
        Search.Clear();
        ImGui.SeparatorText("Out of Lifeline"u8);
        if (ImGui.Button(" Tether HUD "u8))
        {
            Open(eva);
            if (!__instance.IsPartWindowOpen) ImGui.CloseCurrentPopup();
        }
    }

    [StarMapAfterGui]
    public void Gui(double dt)
    {
        if (!visible || Program.Editor != null) return;
        var view = ImGui.GetMainViewport();
        float em = Math.Min(ImGui.GetFontSize(), Math.Max(15, view.WorkSize.X/70));
        var style = ImGui.GetStyle();
        ImGui.PushFont(ImGui.GetFont(), em/(style.FontScaleMain*style.FontScaleDpi));
        ImGui.SetNextWindowPos(view.WorkPos + new float2(3.7f*em, 4*em), ImGuiCond.FirstUseEver);
        // Keep the stock instrument strip clear at low resolution.
        float width = (compact ? 16 : 19)*em + 2*style.WindowPadding.X;
        ImGui.SetNextWindowSizeConstraints(new float2(width,0), new float2(width+em, view.WorkSize.Y*.8f));
        bool show = ImGui.Begin("Out of Lifeline###LifelineHUD"u8, ref visible, ImGuiWindowFlags.AlwaysAutoResize);
        try
        {
            if (show)
            {
                using var zone = Lifelines.Rows.Cpu(3);
                if (ImGui.SmallButton(compact ? "Expand"u8 : "Compact"u8)) { compact = !compact; settings = false; }
                ImGui.SameLine();
                if (ImGui.SmallButton(settings ? "Anchors"u8 : "Tuning"u8)) { settings = !settings; compact = false; }
                ImGui.SameLine();
                ImGui.TextDisabled($"{Lifelines.Lines.Count} active");
                if (settings) Tuning();
                else if (!compact) Picker();
                if (compact) dragging = null;
                if (compact && Lifelines.Lines.Count == 0) ImGui.TextDisabled("No lines deployed"u8);
                Connections();
            }
            else dragging = null;
        }
        finally { ImGui.End(); ImGui.PopFont(); }
        if (!visible) Close();
    }

    private static void Tuning()
    {
        dragging = null;
        ImGui.SeparatorText("Tether response"u8);
        ImGui.SliderFloat("Stiffness"u8, ref Lifelines.Frequency, 1, 10, "%.1f Hz"u8, ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderFloat("Damping"u8, ref Lifelines.Damping, .05f, 1, "%.2f"u8, ImGuiSliderFlags.AlwaysClamp);
        ImGui.TextWrapped("Lower damping gives a stronger rebound."u8);
        ImGui.Checkbox("Allow two lines per EVA"u8, ref Lifelines.Dual);
        if (ImGui.Button(" Reset tuning "u8)) { Lifelines.Frequency = 4; Lifelines.Damping = .24f; }
    }

    private static void Connections()
    {
        for (int i = Lifelines.Lines.Count - 1; i >= 0; --i)
        {
            var line = Lifelines.Lines[i];
            ImGui.Separator();
            ImGui.TextWrapped($"{line.Source.Ship.Id}  >  {line.Anchor.Ship.Id}");
            if (ImGui.SmallButton($"Unclip##{i}")) { Lifelines.Lines.RemoveAt(i); continue; }
            ImGui.SameLine();
            double distance = line.Anchor.Delta(line.Source).Length();
            if (!line.Latched) ImGui.TextDisabled("Casting..."u8);
            else ImGui.TextColored(distance >= line.Length ? Gold : Mint, $"{distance:F2} / {line.Length:F2} m");
            if (ImGui.IsItemHovered())
            {
                if (line.Source.Rail == null) ImGui.SetTooltip($"Suit to #{RailId(line.Anchor.Rail)}");
                else ImGui.SetTooltip($"From #{RailId(line.Source.Rail)} to #{RailId(line.Anchor.Rail)}");
            }
        }
    }

    private static readonly float4 Mint = new(.36f,.9f,.76f,1);
    private static readonly float4 Gold = new(1,.74f,.31f,1);
    private static int RailId(Part? rail)
    {
        int i = 0;
        if (rail?.Tree?.OwningVehicle is { } ship)
            foreach (var part in Lifelines.Rails(ship)) { i++; if (part == rail) return i; }
        return 0;
    }

    private static void Consider(Vehicle ship)
    {
        if (ship.IsDisposed || Ships.Contains(ship)) return;
        if (ship is KittenEva) { Ships.Add(ship); return; }
        if (!Lifelines.Rails(ship).IsEmpty) Ships.Add(ship);
    }

    private static void Picker()
    {
        if (Program.ControlledVehicle is not { } controlled) { ImGui.TextDisabled("Choose a vessel in flight."u8); return; }
        Ships.Clear();
        Consider(controlled);
        foreach (var v in controlled.NearbyVehicles) Consider(v);
        if (selected != null && !selected.IsDisposed && Universe.CurrentSystem?.All.Get<Vehicle>(selected.Hash) == selected)
            Consider(selected);
        if (!Ships.Contains(selected!))
        {
            selected = Ships.Count > 0 ? Ships[0] : null;
            sourceRail = null;
            dragging = null;
        }
        if (selected == null) { ImGui.TextWrapped("No EVA or Tether Anchor nearby."u8); return; }
        ImGui.SetNextItemWidth(14.5f*ImGui.GetFontSize());
        if (ImGui.BeginCombo("From"u8, selected.Id))
        {
            foreach (var ship in Ships)
                if (ImGui.Selectable(ship.Id, ship == selected)) { Open(ship); break; }
            ImGui.EndCombo();
        }
        bool pickingSource = selected is not KittenEva && sourceRail == null;
        Source source = new(selected, sourceRail);
        Visible.Clear();
        if (pickingSource)
        {
            ImGui.TextColored(Gold,"Pick a starting anchor"u8);
            foreach (var part in Lifelines.Rails(selected)) Visible.Add(new Anchor(selected, part));
        }
        else
        {
            if (!source.Valid) { Open(selected); return; }
            if (sourceRail != null && ImGui.SmallButton($"Change start   #{RailId(sourceRail)}   {Size(sourceRail)}"))
            { Open(selected); return; }
            Lifelines.Nearby(source, Targets);
            if (Targets.Count == 0)
            {
                dragging = null;
                ImGui.TextWrapped("No other anchor within 10 m of this point."u8);
                return;
            }
            if (!Targets.Exists(MatchesTarget)) { target = Targets[0].Ship; page = 0; }
            ImGui.SetNextItemWidth(14.5f*ImGui.GetFontSize());
            if (ImGui.BeginCombo("To"u8, target!.Id))
            {
                Vehicle? last = null;
                foreach (var a in Targets)
                {
                    if (a.Ship == last) continue;
                    last = a.Ship;
                    if (ImGui.Selectable(last.Id, target == last)) { target = last; page = 0; }
                }
                ImGui.EndCombo();
            }
            foreach (var a in Targets) if (a.Ship == target) Visible.Add(a);
            if (Lifelines.Dual && selected is KittenEva && HasOne(source)) ImGui.Checkbox("Add second line"u8, ref add);
            else add = false;
        }
        if (ImGui.SmallButton(side ? "Side  /  rotate"u8 : "Top  /  rotate"u8)) side = !side;
        page = Math.Clamp(page,0,(Visible.Count-1)/6);
        if (Visible.Count > 6)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(" < "u8)) page = Math.Max(0,page-1);
            ImGui.SameLine();
            ImGui.Text($"{page+1}/{(Visible.Count+5)/6}");
            ImGui.SameLine();
            if (ImGui.SmallButton(" > "u8)) page = Math.Min((Visible.Count-1)/6,page+1);
        }
        if (Visible.Count == 0) return;
        var hit = Diagram(Visible[0].Ship);
        if (pickingSource)
        {
            if (hit is { } start && ImGui.IsItemClicked()) { sourceRail = start.Rail; page = 0; }
            return;
        }
        if (hit is { } pick && ImGui.IsItemActivated()) { dragging = pick; startX = ImGui.GetMousePos().X; feedback = null; }
        ImGui.SetNextItemWidth(10.4f*ImGui.GetFontSize());
        ImGui.SliderFloat("Extra length"u8, ref extra, 0, 5, "+ %.2f m"u8, ImGuiSliderFlags.AlwaysClamp);
        if (dragging is not { } anchor)
        {
            if (feedback != null) ImGui.TextWrapped(feedback);
            else if (hit is { } hover) ImGui.TextColored(Mint, $"Reach {hover.Delta(source).Length():F2} m   /   Click to clip");
            else ImGui.TextDisabled("Click to clip. Drag for slack."u8);
            return;
        }
        if (!Visible.Contains(anchor) || ImGui.IsMouseDown(ImGuiMouseButton.Right)) { dragging = null; return; }
        float slack = Math.Clamp(extra + (ImGui.GetMousePos().X-startX)/40f, 0, 5);
        ImGui.TextColored(Gold,$"+{slack:F2} m   /   Total {anchor.Delta(source).Length()+slack:F2} m");
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            if (Lifelines.Throw(source, anchor, slack, add)) { extra = 0; add = false; }
            else feedback = "Pick another anchor on this ship.";
            dragging = null;
        }
        else if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) dragging = null;
    }

    private static bool MatchesTarget(Anchor a) => a.Ship == target;
    private static bool HasOne(Source source)
    {
        int n = 0;
        foreach (var line in Lifelines.Lines) if (line.Source == source) n++;
        return n == 1;
    }

    private static string Size(Part p) => p.Template.Id switch
    {
        "OutOfOptions_TetherAnchor250" => ".25 m",
        "OutOfOptions_TetherAnchor500" => ".5 m",
        "OutOfOptions_TetherAnchor1000" => "1 m",
        _ => "2 m"
    };
    private static Anchor? Diagram(Vehicle ship)
    {
        var d = ImGui.GetWindowDrawList();
        float em = ImGui.GetFontSize();
        var at = ImGui.GetCursorScreenPos();
        var size = new float2(19*em,8*em);
        ImGui.InvisibleButton("##schematic"u8,size);
        d.AddRectFilled(at,at+size,new ImColor8(13,24,34),5);
        var grid = new ImColor8(29,46,60);
        for (float x=em; x<size.X; x+=em)
            d.AddLine(at+new float2(x,0),at+new float2(x,size.Y),grid);
        for (float y=em; y<size.Y; y+=em)
            d.AddLine(at+new float2(0,y),at+new float2(size.X,y),grid);
        float2 Plane(double3 p) => new((float)(side ? p.Z : p.Y), (float)-p.X);
        float2 lo = Plane(Visible[0].Point), hi = lo;
        foreach (var part in ship.Parts.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            if (a.X>b.X || a.Y>b.Y || a.Z>b.Z || !double.IsFinite((b-a).Length())) continue;
            var p = Plane(a);
            var q = Plane(b);
            lo = new(Math.Min(lo.X,p.X),Math.Min(lo.Y,q.Y));
            hi = new(Math.Max(hi.X,q.X),Math.Max(hi.Y,p.Y));
        }
        var center = (hi+lo)*.5f;
        float scale = Math.Min(7*em/Math.Max(.01f,hi.X-lo.X),6.5f*em/Math.Max(.01f,hi.Y-lo.Y));
        float2 Screen(double3 p) => at + size*.5f + (Plane(p)-center)*scale;
        foreach (var part in ship.Parts.Parts)
        {
            var (a,b) = part.BoundingBoxVehicleAsmb;
            var p = Screen(a);
            var q = Screen(b);
            if (!(q.X>p.X && p.Y>q.Y) || !float.IsFinite((q-p).Length())) continue;
            d.AddRectFilled(new float2(p.X,q.Y),new float2(q.X,p.Y),new ImColor8(127,167,195,80),4);
            d.AddRect(new float2(p.X,q.Y),new float2(q.X,p.Y),new ImColor8(142,179,205,160),4);
        }
        // Keep hit targets distinct even for perfectly overlapping projections.
        int first = page*6, count = Math.Min(6,Visible.Count-first);
        var mouse = ImGui.GetMousePos();
        Anchor? hit = null;
        int hovered = -1;
        float nearest = .75f*em;
        Span<float2> pins = stackalloc float2[6];
        Span<float2> labels = stackalloc float2[6];
        var half = new float2(2.45f,.8f)*em;
        for (int i = 0; i < count; ++i)
        {
            pins[i] = Screen(Visible[first+i].Point);
            labels[i] = at + new float2(i%2==0 ? 2.8f : 16.2f, 1.4f + 2.6f*(i/2))*em;
            var offset = mouse-labels[i];
            float dist = (mouse-pins[i]).Length();
            if (Math.Abs(offset.X)<half.X && Math.Abs(offset.Y)<half.Y) { hovered = i; nearest = 0; }
            else if (dist < nearest) { hovered = i; nearest = dist; }
        }
        if (!ImGui.IsItemHovered() && !ImGui.IsItemActive()) hovered = -1;
        for (int i=0; i<count; ++i)
        {
            var a = Visible[first+i];
            var p = pins[i];
            var label = labels[i];
            if (i == hovered) hit = a;
            bool hot = i == hovered || dragging == a;
            bool clipped = false;
            foreach (var line in Lifelines.Lines)
                clipped |= line.Anchor == a || line.Source.Rail == a.Rail;
            var accent = hot ? new ImColor8(255,197,83) :
                clipped ? new ImColor8(66,219,182) : new ImColor8(255,110,77);
            d.AddLine(p,label,accent,hot ? 2 : 1);
            d.AddCircleFilled(p,hot ? 5 : 3,accent);
            d.AddRectFilled(label-half,label+half,new ImColor8(24,40,55),4);
            d.AddRect(label-half,label+half,accent,4);
            int number = RailId(a.Rail);
            var textSize = ImGui.CalcTextSize($"{number:00}  {Size(a.Rail)}");
            d.AddText(label-textSize*.5f,new ImColor8(246,245,237),$"{number:00}  {Size(a.Rail)}");
        }
        return hit;
    }
}
