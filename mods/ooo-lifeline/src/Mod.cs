using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.KsaAbstractions;
using StarMap.API;
using MeowSci.ModsMenu;

namespace OutOfOptions.Lifeline;

[StarMapMod]
public sealed partial class Mod
{
    private readonly Harmony harmony = new("MeowSci.OutOfLifeline");
    private static bool settings;
    private static float2 reachCenter, resetTuningCenter;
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
    private static bool side;
    public bool ImmediateUnload => false;

    [StarMapBeforeMain]
    public void BeforeMain() => TetherSaves.Install(harmony);

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            Draw.Material = ModLibrary.Get<PbrMaterialReference>("OL_MetalAndSleeve");
            Backpack.Model = PartModel.Get((PartModelModule.Template)ModLibrary.Get<SubPartTemplate>("OL_Harness_Visual").Components[0]);
            harmony.PatchAll(typeof(Lifelines).Assembly);
            harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle),typeof(Vehicle)]),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Details)));
            harmony.Patch(AccessTools.Method(typeof(Universe), nameof(Universe.DeserializeSave)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Close)));
            HotkeyGuard.Patch(harmony);
            Placement.Load();
            ModsMenu.Install(harmony,"Out of Lifeline",Menu);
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
        ModsMenu.Uninstall();
        Draw.Material = null;
        Backpack.Model = null;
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
        settings = quick = compact = false;
        markerCount = 0;
        moving = sizing = false;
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

    private static void Tuning()
    {
        dragging = null;
        ImGui.TextColored(Mint,"NEW CONNECTIONS"u8);
        int reach = Lifelines.InitialReach;
        float em = ImGui.GetFontSize();
        ImGui.SetNextItemWidth(11.5f*em);
        reachCenter = ImGui.GetCursorScreenPos()+new float2(5.75f,.65f)*em-ImGui.GetMainViewport().Pos;
        if (ImGui.SliderInt("Initial reach"u8,ref reach,Lifelines.MinReach,Lifelines.MaxLength,"%d m"u8,ImGuiSliderFlags.AlwaysClamp))
            Lifelines.InitialReach = reach;
        if (ImGui.IsItemDeactivatedAfterEdit()) layout.Save();
        ImGui.TextWrapped("Maximum distance to clip an EVA or connect two vessels."u8);
        ImGui.Separator();
        ImGui.TextColored(Mint,"TETHER RESPONSE"u8);
        ImGui.SliderFloat("Stiffness"u8, ref Lifelines.Frequency, 1, 10, "%.1f Hz"u8, ImGuiSliderFlags.AlwaysClamp);
        ImGui.SliderFloat("Damping"u8, ref Lifelines.Damping, .05f, 1, "%.2f"u8, ImGuiSliderFlags.AlwaysClamp);

        ImGui.SliderFloat("Rigidity"u8, ref Lifelines.Rigidity, 0, 1, "%.2f"u8, ImGuiSliderFlags.AlwaysClamp);
        ImGui.TextWrapped("Rigidity resists folds. Lower damping increases rebound."u8);
        resetTuningCenter = ImGui.GetCursorScreenPos()+new float2(2,.65f)*em-ImGui.GetMainViewport().Pos;
        if (ImGui.Button(" Reset tuning "u8))
        {
            Lifelines.Frequency = 4;
            Lifelines.Damping = .24f;
            Lifelines.Rigidity = .68f;
            Lifelines.InitialReach = Lifelines.DefaultReach;
            layout.Save();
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
        markerCount = 0;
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
        if (selected == null) { ImGui.TextWrapped("No EVA, anchor or spool nearby."u8); return; }
        ImGui.SetNextItemWidth(14.5f*ImGui.GetFontSize());
        if (ImGui.BeginCombo("From"u8, selected.Id))
        {
            foreach (var ship in Ships)
                if (ImGui.Selectable(ship.Id, ship == selected)) { bool keep = quick; Open(ship); quick = keep; break; }
            ImGui.EndCombo();
        }
        if (quick)
        {
            WorldPicker();
            return;
        }
        bool pickingSource = selected is not KittenEva && sourceRail == null;
        Source source = new(selected, sourceRail);
        Visible.Clear();
        if (pickingSource)
        {
            ImGui.TextColored(Gold,"Pick an anchor or spool"u8);
            foreach (var part in Lifelines.Rails(selected)) Visible.Add(new Anchor(selected, part));
        }
        else
        {
            if (!source.Valid) { Open(selected); return; }
            if (sourceRail != null && ImGui.SmallButton($"Change start   #{RailId(sourceRail)}   {Size(sourceRail)}"))
            { Open(selected); return; }
            if (source.IsSpool) SpoolHint(source);
            Lifelines.Nearby(source, Targets);
            if (Targets.Count == 0)
            {
                dragging = null;
                ImGui.TextWrapped($"No target within {Lifelines.InitialReach} m of this point.");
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
        double distance = anchor.Delta(source).Length();
        float slack = Math.Clamp(extra + (ImGui.GetMousePos().X-startX)/40f, 0, Lifelines.SlackLimit(distance));
        ImGui.TextColored(Gold,$"+{slack:F2} m   /   Total {distance+slack:F2} m");
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            if (Lifelines.Throw(source, anchor, slack)) { extra = 0; }
            else feedback = Failure(source);
            dragging = null;
        }
        else if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) dragging = null;
    }

    private static void SpoolHint(Source source)
    {
        if (Lifelines.Used(source) != 0) ImGui.TextColored(Gold,"Retarget to reel in and recast"u8);
        else ImGui.TextDisabled($"EVA or anchor in sight / {Lifelines.InitialReach} m");
    }

    private static bool MatchesTarget(Anchor a) => a.Ship == target;
    private static string Failure(Source source) =>
        source.Rail == null && Lifelines.Used(source) >= Lifelines.Capacity
            ? "Four lines in use. Unclip one first." : "Already linked or out of reach.";

    private static string Size(Part? p) => p?.Template.Id switch
    {
        null => "EVA",
        "OutOfOptions_TetherSpool" => "Spool",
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
        d.AddRectFilled(at,at+size,new ImColor8(5,12,18,155),5);
        var grid = new ImColor8(161,183,193,23);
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
                clipped |= line.Anchor == a || (line.Source.Ship == a.Ship && line.Source.Rail == a.Rail);
            var accent = hot ? new ImColor8(255,197,83) :
                clipped ? new ImColor8(66,219,182) : new ImColor8(162,245,86);
            d.AddLine(p,label,accent,hot ? 2 : 1);
            d.AddCircleFilled(p,hot ? 5 : 3,accent);
            d.AddRectFilled(label-half,label+half,new ImColor8(24,40,55),4);
            d.AddRect(label-half,label+half,accent,4);
            int number = RailId(a.Rail);
            var textSize = a.Rail == null ? ImGui.CalcTextSize("EVA"u8) : ImGui.CalcTextSize($"{number:00}  {Size(a.Rail)}");
            var textAt = label-textSize*.5f;
            var ink = new ImColor8(246,245,237);
            if (a.Rail == null) d.AddText(textAt,ink,"EVA"u8);
            else d.AddText(textAt,ink,$"{number:00}  {Size(a.Rail)}");
        }
        if (ship is KittenEva) Cat(d,Screen(Lifelines.Harness),1.6f*em,Lime);
        if (selected is KittenEva kitten)
        {
            // The two views share the vessel transform, zoom and projection.
            // Keep the icon out of the callout columns without shrinking a
            // small craft to a speck when the EVA approaches the reach limit.
            var local = ship.CenterOfMassAsmb +
                (kitten.GetPositionEcl()-ship.GetPositionEcl()).Transform(ship.Body2Cce.Inverse());
            var mid = at+size*.5f;
            var offset = Screen(local)-mid;
            float extent = Math.Max(Math.Abs(offset.X)/(3.42f*em),Math.Abs(offset.Y)/(3.18f*em));
            var cat = mid+offset/Math.Max(1,extent);
            var ink = new ImColor8(255,210,90);
            if (extent>1)
            {
                var axis = offset/offset.Length();
                var normal = new float2(-axis.Y,axis.X);
                var root = cat+axis*(.52f*em);
                d.AddTriangleFilled(root+axis*(.24f*em),root+normal*(.18f*em),root-normal*(.18f*em),ink);
            }
            // A top view can project the kitten exactly onto its chosen rail.
            // Offset the glyph only in that case and mark its true position.
            float2 glyph = cat;
            for (int i=0;i<count;i++)
            {
                if ((pins[i]-cat).Length() > .79f*em) continue;
                glyph.X += cat.X < mid.X ? 1.28f*em : -1.28f*em;
                d.AddLine(cat,glyph,ink,Math.Max(1,.06f*em));
                d.AddCircleFilled(cat,.12f*em,ink);
                break;
            }
            Cat(d,glyph,1.46f*em,ink);
            if (ImGui.IsItemHovered() && (mouse-glyph).Length() < .64f*em)
                ImGui.SetItemTooltip($"{kitten.Id}   /   {(kitten.GetPositionEcl()-ship.GetPositionEcl()).Length():F1} m from centre");
        }
        return hit;
    }

    // Same silhouette as the Spaceport map, drawn after the rail leaders.
    private static void Cat(ImDrawListPtr draw, float2 centre, float size, ImColor8 ink)
    {
        float2 P(float x, float y) => centre + new float2(x,y)*size;
        Span<float2> cat = stackalloc float2[]
        {
            P(-.35f,-.34f), P(-.14f,-.21f), P(.14f,-.21f), P(.35f,-.34f), P(.36f,.08f),
            P(.26f,.24f), P(.1f,.31f), P(-.1f,.31f), P(-.26f,.24f), P(-.36f,.08f)
        };
        draw.AddConcavePolyFilled(cat,new ImColor8(10,18,24,215));
        draw.AddPolyline(cat,ink,ImDrawFlags.Closed,Math.Max(1.2f,size*.075f));
        draw.AddCircleFilled(P(-.14f,.017f),.055f*size,ink);
        draw.AddCircleFilled(P(.14f,.017f),.055f*size,ink);
    }
}
