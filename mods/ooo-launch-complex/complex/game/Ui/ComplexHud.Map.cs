using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using System.Runtime.InteropServices;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class ComplexHud
{
    private static readonly ImColor8 MapGround = new(6, 16, 25, 134), Road = new(175, 198, 211, 148),
        Shell = new(161, 203, 215, 220), Wash = new(121, 196, 213, 33), Grid = new(191, 222, 233, 18),
        Ice = new(154, 207, 255, 255), Lilac = new(218, 194, 255, 255), Coral = new(255, 163, 145, 255), Backing = new(3, 12, 19, 245);

    private static bool _showKittens = true, _showRovers = true, _showCarts = true, _showRockets = true;
    private static readonly Dictionary<string, float2> Facilities = [];
    internal static IReadOnlyDictionary<string, float2> FacilityCentres => Facilities;
    internal static string? HoveredFacility, HoveredCart;
    internal static CartDetails? HoveredCartDetails;

    private static void ClearMapHoverTrace()
    {
        Facilities.Clear();
        HoveredFacility = HoveredCart = null;
        HoveredCartDetails = null;
    }

    private static readonly List<(float2 Centre, float2 Half)> Occupied = [];
    private static readonly float2[] RailSamples = new float2[17];
    private static RailPath? _sampledRail;

    /// <summary>North up. Every point, including a passenger and the moving platform, uses one site-metre projection.</summary>
    private static void Map(Canvas h, Canvas header, float filterEm, float leftWidth, LaunchComplexSystem system, Func<Vehicle, bool> addQuickSwitch)
    {
        var layout = system.Layout!;
        var draw = h.Draw;
        var top = h.P(.45f, 1.95f);
        var bottom = h.P(17.55f, 14.45f);
        Occupied.Clear();
        draw.AddRectFilled(top, bottom, MapGround, .22f * h.Em);
        draw.AddRect(top, bottom, Track, .22f * h.Em);
        float em = h.Em, stroke = h.Stroke;
        float metre = (float)(8 * em / Math.Max(1, layout.Flatten.FlatRadius));
        var centre = layout.Flatten.Centre;
        var origin = h.P(9, 8.55f) + new float2(-(float)centre.X, (float)centre.Y) * metre;
        float2 Point(double x, double y) => origin + new float2((float)x, -(float)y) * metre;
        float2 At(SitePoint p) => Point(p.X, p.Y);

        void Path(IReadOnlyList<SitePoint> points, bool closed, ImColor8 ink)
        {
            int count = points.Count;
            if (count < 2) return;
            var first = At(points[0]);
            var previous = first;
            for (int i = 1; i < count; i++)
            {
                var next = At(points[i]);
                draw.AddLine(previous, next, ink, stroke);
                previous = next;
            }
            if (closed) draw.AddLine(previous, first, ink, stroke);
        }
        void Ring(SitePoint p, double radius)
        {
            var centre = At(p);
            draw.AddCircleFilled(centre, (float)radius * metre, Wash, 32);
            draw.AddCircle(centre, (float)radius * metre, Shell, 32, stroke);
        }
        void Label(SitePoint p, float x, float y, string id, ImString label, ImString description)
        {
            var mid = At(p) + new float2(x, y) * em;
            float size = .73f * em;
            var font = h.Font;
            var pos = mid - font.CalcTextSizeA(size, float.MaxValue, 0, label) / 2;
            Occupied.Add((mid, mid - pos));
            draw.AddText(font, size, pos + new float2(1), ImColor8.Black, label);
            draw.AddText(font, size, pos, Muted, label);
            var half = mid - pos + new float2(.13f * em);
            Facilities[id] = mid - h.Viewport;
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(mid - half, mid + half))
            {
                HoveredFacility = id;
                ImGui.SetTooltip(description);
            }
        }

        var kittens = ComplexActions.Kittens(system);
        var rovers = ComplexActions.Rovers(system);
        var rockets = ComplexActions.Spacecraft(system);
        int carts = 0;
        for (int i = 0; i < rovers.Count; i++)
            if (rovers[i].IsCart) carts++;
        // These controls have their own band above the geographic map. Cap the filters at standard size.
        var filters = header with
        {
            At = header.At + new float2(.75f, 2.24f) * (header.Em - filterEm),
            Em = filterEm
        };
        Filter(filters, .75f, "kitten", "Kittens"u8, kittens.Count, Mint, ref _showKittens, 0);
        Filter(filters, 3.35f, "rover", "Rovers"u8, rovers.Count - carts, Ice, ref _showRovers, 1);
        Filter(filters, 5.95f, "cart", "Golf carts"u8, carts, Lilac, ref _showCarts, 2);
        Filter(filters, 8.55f, "rocket", "Spacecraft"u8, rockets.Count, Coral, ref _showRockets, 3);
        var readout = header.P(.75f, 3.45f);
        var readoutEnd = new float2(header.At.X + leftWidth - .45f * header.Em, header.P(0, 4.35f).Y);
        ImGui.PushClipRect(readout, readoutEnd, true);
        header.Text(.85f, 3.95f, .72f, Muted, "CONTROLLING"u8);
        header.Text(5.15f, 3.95f, .84f, Gold, Program.ControlledVehicle?.Id ?? "None");
        ImGui.PopClipRect();
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(readout, readoutEnd) && Program.ControlledVehicle is { } controlled)
            ImGui.SetTooltip($"Controlling {controlled.Id}");
        draw.AddLine(header.P(.45f, 4.45f), new float2(header.At.X + leftWidth - .45f * header.Em, header.P(0, 4.45f).Y), Track);
        Occupied.Add((h.P(16.73f, 2.9f), new float2(.4f, .78f) * em));

        ImGui.PushClipRect(top, bottom, true);
        try
        {
            for (int k = -4; k <= 4; k++)
            {
                float y = origin.Y + 100 * k * metre, x = origin.X + 100 * k * metre;
                draw.AddLine(new float2(x, top.Y), new float2(x, bottom.Y), Grid);
                draw.AddLine(new float2(top.X, y), new float2(bottom.X, y), Grid);
            }
            Path(layout.Paths.Loop, true, Road);
            for (int i = 0; i < layout.Paths.Spurs.Count; i++) Path(layout.Paths.Spurs[i], false, Road);
            Path(layout.Paths.Hall, false, Road);
            Path(layout.Plaza, true, Road);

            Ring(layout.Vab.Centre, layout.Vab.BaseRadius);
            if (layout.Domes.TryGetValue("admin", out var control))
            {
                Ring(control.Centre, control.Radius);
                Label(control.Centre, -2.4f, -.72f, "control", "CONTROL"u8,
                    "Mission Control\nReception and the mission control gallery • Spawn or teleport an EVA kitten"u8);
            }
            if (layout.Domes.TryGetValue("crew", out var crew))
            {
                Ring(crew.Centre, crew.Radius);
                Label(crew.Centre, -1.32f, 1.08f, "crew", "CREW"u8,
                    "Astronaut Hall and Crew Quarters\nSpawn or teleport an EVA kitten"u8);
            }
            if (layout.Domes.TryGetValue("science", out var science))
            {
                Ring(science.Centre, science.Radius);
                Label(science.Centre, -.25f, 1.58f, "science", "SCIENCE"u8,
                    "Science Center\nSpawn or teleport an EVA kitten"u8);
            }
            Label(layout.Vab.Centre, 0, -1.16f, "shed", "SIMON’S SHED"u8,
                "Simon’s Shed • Vehicle Assembly Building (VAB)\nBuild a rocket or rover, visit the floor, gallery or work deck, or roll the platform here"u8);
            var pad = layout.Rail.Pad;
            draw.AddCircle(At(pad), metre * (float)layout.Pad.BermRadius, Road, 32, stroke);
            Ring(pad, layout.Pad.Radius);
            for (int i = 0; i < layout.Pad.Tanks.Count; i++)
            {
                var tank = layout.Pad.Tanks[i];
                Ring(tank.Centre, tank.Radius);
            }
            draw.AddLine(At(pad), Point(layout.Pad.TrenchEast, pad.Y), Road, stroke);
            Label(pad, 2.5f, 0, "pad", "LC-1"u8,
                "OWW LC-1 Launch Pad\nRoll the platform here to launch, or spawn or teleport a kitten at the pad"u8);
            Railway(system, h, origin, metre);

            var dish = layout.Dish;
            Ring(dish.Centre, dish.ClearRadius);
            Ring(dish.Centre, dish.TowerRadius);
            Label(dish.Centre, 1.9f, 0, "dish", "DISH"u8,
                "Parkes Ground Station\nUse Dish to aim, stow, track or switch its lights"u8);

            for (int i = 0; i < system.Scene!.Places.Count; i++)
                if (system.Scene.Places[i].Id == "plaza")
                {
                    var p = system.Scene.Places[i].Position;
                    Label(new SitePoint(p.X, p.Y), 1.35f, -.15f, "plaza", "PLAZA"u8,
                        "Plaza and McDEANS\nSpawn or teleport an EVA kitten • Golf cart parking"u8);
                    break;
                }

            if (layout.Proving is { } proving)
            {
                Path(proving.Main, true, Shell);
                Path(proving.Inner, false, Road);
                Path(proving.Link, false, Road);
                Path(proving.Outer, false, Road);
                Label(proving.Area.Centre, 0, 1.75f, "proving", "JAZZY"u8,
                    "Jazzy Rover Proving Grounds\nLaunch and drive rovers on the test course, or visit as an EVA kitten"u8);
            }
            if (layout.EngineTest is { } engines)
            {
                var semi = new float2((float)engines.Semi.X, (float)engines.Semi.Y) * metre;
                draw.AddEllipse(At(engines.Centre), semi, Road, 0, 32, stroke);
                var places = system.Scene!.Places;
                for (int i = 0; i < places.Count; i++)
                {
                    var stand = places[i];
                    if (!stand.Id.StartsWith("engine-stand-", StringComparison.Ordinal)) continue;
                    var p = Point(stand.Position.X, stand.Position.Y);
                    var box = new float2(.17f * em);
                    draw.AddRect(p - box, p + box, Shell, 0, ImDrawFlags.None, stroke);
                }
                Label(engines.Centre, 0, .86f, "engines", "ENGINES"u8,
                    "Engine Testing Site\nVisit the bunker and three stands. Engine tests come later."u8);
            }

            h.Text(16.73f, 3.21f, .68f, Muted, "N"u8, centred: true);
            draw.AddTriangleFilled(h.P(16.73f, 2.23f), h.P(16.52f, 2.83f), h.P(16.94f, 2.83f), Muted);
            // Place all icons and draw leaders first so no line crosses an ear or wheel.
            var cat = new float2(.66f * em);
            var car = new float2(.58f, .44f) * em;
            for (int i = 0; _showKittens && i < kittens.Count; i++)
            {
                var kitten = kittens[i];
                Markers[kitten.Name] = Place(h, Point(kitten.Position.X, kitten.Position.Y), top, bottom, cat);
            }
            for (int i = 0; i < rovers.Count; i++)
            {
                var rover = rovers[i];
                if (rover.IsCart ? !_showCarts : !_showRovers) continue;
                Rovers[rover.Id] = Place(h, Point(rover.Position.X, rover.Position.Y), top, bottom, car);
            }
            for (int i = 0; _showRockets && i < rockets.Count; i++)
            {
                var rocket = rockets[i];
                Rockets[rocket.Id] = Place(h, Point(rocket.Position.X, rocket.Position.Y), top, bottom, cat);
            }

            // One shared ID scope per marker kind. Each button still hashes its own live name or vehicle id.
            ImGui.BeginDisabled(KSA.Program.IsEditorOpen);
            ImGui.PushID((int)Command.Switch);
            for (int i = 0; _showKittens && i < kittens.Count; i++)
            {
                var kitten = kittens[i];
                var at = Markers[kitten.Name] + h.Viewport;
                bool hot = Marker(at, cat, Command.Switch, kitten.Name, system, addQuickSwitch, kitten.Aboard);
                draw.AddCircleFilled(at, cat.X, Backing, 24);
                if (hot) draw.AddCircle(at, cat.X, Ink, 24, stroke);
                Cat(draw, at, 2 * cat.X, hot ? Ink : kitten.Controlled ? Gold : Mint);
            }
            ImGui.PopID();
            ImGui.PushID((int)Command.SwitchRover);
            for (int i = 0; i < rovers.Count; i++)
            {
                var rover = rovers[i];
                if (rover.IsCart ? !_showCarts : !_showRovers) continue;
                var at = Rovers[rover.Id] + h.Viewport;
                bool hot = Marker(at, car, Command.SwitchRover, rover.Id, system, addQuickSwitch, customTooltip: rover.IsCart);
                if (hot && rover.IsCart && ComplexActions.CartInfo(system, rover.Id) is { } details) CartTooltip(rover.Id, details);
                draw.AddRectFilled(at - car, at + car, Backing, .23f * em);
                if (hot) draw.AddRect(at - car, at + car, Ink, .23f * em);
                Car(draw, at, em, hot ? Ink : rover.Controlled ? Gold : rover.IsCart ? Lilac : Ice, rover.IsCart);
            }
            ImGui.PopID();
            ImGui.PushID((int)Command.SwitchRocket);
            for (int i = 0; _showRockets && i < rockets.Count; i++)
            {
                var rocket = rockets[i];
                var at = Rockets[rocket.Id] + h.Viewport;
                bool hot = Marker(at, cat, Command.SwitchRocket, rocket.Id, system, addQuickSwitch);
                draw.AddCircleFilled(at, cat.X, Backing, 24);
                if (hot) draw.AddCircle(at, cat.X, Ink, 24, stroke);
                Rocket(draw, at, em, hot ? Ink : rocket.Controlled ? Gold : Coral);
            }
            ImGui.PopID();
            ImGui.EndDisabled();
        }
        finally { ImGui.PopClipRect(); }
    }

    private static void Filter(Canvas h, float x, string id, ImString kind, int count, ImColor8 ink, ref bool visible, int icon)
    {
        float2 at = h.P(x, 2.24f), size = new float2(2.42f, 1.16f) * h.Em;
        ImGui.SetCursorScreenPos(at);
        if (ImGui.InvisibleButton(id, size)) visible = !visible;
        bool hot = ImGui.IsItemHovered();
        Filters[id] = at + size / 2 - h.Viewport;
        FilterCounts[id] = count;
        if (hot)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.BeginTooltip())
            {
                ImGui.Text(kind);
                ImGui.Text($"{count} • Click to {(visible ? "hide" : "show")} markers.");
                ImGui.EndTooltip();
            }
        }
        h.Draw.AddRectFilled(at, at + size, hot ? Track : Idle, .2f * h.Em);
        ImColor8 colour = visible ? ink : Dim;
        float2 glyph = h.P(x + .57f, 2.82f);
        switch (icon)
        {
            case 0: Cat(h.Draw, glyph, h.Em, colour); break;
            case 1: Car(h.Draw, glyph, h.Em, colour, false); break;
            case 2: Car(h.Draw, glyph, h.Em, colour, true); break;
            default: Rocket(h.Draw, glyph, h.Em, colour); break;
        }
        h.Text(x + 1.24f, 2.82f, .84f, colour, $"{count}");
    }

    private static void CartTooltip(string id, CartDetails details)
    {
        if (!ImGui.BeginTooltip()) return;
        HoveredCart = id;
        HoveredCartDetails = details;
        if (details.Occupied == 0)
        {
            ImGui.Text($"Focus {id}");
            ImGui.TextDisabled("An empty cart needs a kitten beside a free seat."u8);
            ImGui.TextDisabled($"Press {Input.GetAssignmentString(InputAction.Board)} to board.");
        }
        else ImGui.Text($"Control {id}");
        ImGui.Text($"Seats occupied: {details.Occupied}/{details.Seats}");
        if (double.IsFinite(details.Charge)) ImGui.Text($"Charge: {details.Charge:P0}");
        else ImGui.TextDisabled("Charge unavailable"u8);
        if (details.Bay is { } bay) ImGui.Text($"{(details.Parked ? "Parked" : "Moving")} at bay {bay.Row}-{bay.Index}");
        else ImGui.Text(details.Parked ? "Stopped away from a bay"u8 : "Away from parking bays"u8);
        if (details.ChargesAtOwnBay) ImGui.TextDisabled("Recharges automatically when left unattended in its own bay."u8);
        ImGui.TextDisabled("Right-click to add to Quick Switch"u8);
        ImGui.EndTooltip();
    }

    private static void Railway(LaunchComplexSystem system, Canvas h, float2 origin, float metre)
    {
        var rail = system.Rail!;
        static float2 XY(SitePose pose) => new(pose.Position.X, -pose.Position.Y);
        // Only site metres are fixed. Project them again after each move, resize or scale change.
        if (!ReferenceEquals(_sampledRail, rail))
        {
            RailSamples[0] = XY(rail.At(rail.Start));
            for (int i = 1; i < RailSamples.Length; i++)
                RailSamples[i] = XY(rail.At(rail.Start + (rail.End - rail.Start) * i / (RailSamples.Length - 1)));
            _sampledRail = rail;
        }
        float2 offset = new(0, (float)system.Layout!.Rail.TrackSpacing * metre / 2);
        float2 last = origin + RailSamples[0] * metre;
        for (int i = 1; i < RailSamples.Length; i++)
        {
            float2 next = origin + RailSamples[i] * metre;
            h.Draw.AddLine(last - offset, next - offset, Shell, h.Stroke);
            h.Draw.AddLine(last + offset, next + offset, Shell, h.Stroke);
            last = next;
        }
        var deck = origin + XY(rail.Platform(system.Run!.Distance)) * metre;
        var half = new float2(.29f * h.Em);
        Occupied.Add((deck, half));
        h.Draw.AddRectFilled(deck - half, deck + half, Gold, .06f * h.Em);
        h.Draw.AddCircleFilled(deck, .12f * h.Em, ImColor8.Black);
    }

    private static bool Marker(float2 at, float2 half, Command action, string id, LaunchComplexSystem system,
        Func<Vehicle, bool> addQuickSwitch, string? aboard = null, bool customTooltip = false)
    {
        ImGui.SetCursorScreenPos(at - half);
        if (ImGui.InvisibleButton(id, half * 2)) Request(action, id);
        bool hot = ImGui.IsItemHovered();
        bool contextOpen = false;
        if (!Program.IsEditorOpen)
        {
            ImGui.PushStyleColor(ImGuiCol.PopupBg, PopupGlass);
            contextOpen = ImGui.BeginPopupContextItem(id);
            ImGui.PopStyleColor();
        }
        if (contextOpen)
        {
            PushHudControlPalette();
            try
            {
                // Re-read the marker's live vessel, including the crew seat, before adding its host.
                var vessel = ComplexActions.ResolveMarker(system, id, action == Command.Switch);
                bool clicked = ImGui.MenuItem("Add to Quick Switch"u8, enabled: vessel != null);
                QuickSwitchContextCentre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2 - ImGui.GetMainViewport().Pos;
                QuickSwitchContextTarget = vessel?.Id;
                if (clicked && vessel != null)
                {
                    bool added = addQuickSwitch(vessel);
                    Message = added ? $"Added {vessel.Id} to Quick Switch." : $"{vessel.Id} already listed or switching unavailable.";
                    MessageIsError = !added;
                    _messageAt = Environment.TickCount64;
                }
            }
            finally
            {
                PopHudControlPalette();
                ImGui.EndPopup();
            }
            return false;
        }
        if (hot)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!customTooltip && ImGui.BeginTooltip())
            {
                if (aboard != null) ImGui.Text($"{id} aboard {aboard}   •   Control {aboard}");
                else ImGui.Text($"Control {id}");
                ImGui.TextDisabled("Right-click to add to Quick Switch"u8);
                ImGui.EndTooltip();
            }
        }
        return hot;
    }

    private static void Cat(ImDrawListPtr draw, float2 centre, float side, ImColor8 ink)
    {
        float2 P(float x, float y) => centre + new float2(x, y) * side;
        Span<float2> cat = stackalloc float2[]
        {
            P(-.35f, -.34f), P(-.14f, -.21f), P(.14f, -.21f), P(.35f, -.34f), P(.36f, .08f),
            P(.26f, .24f), P(.1f, .31f), P(-.1f, .31f), P(-.26f, .24f), P(-.36f, .08f)
        };
        draw.AddPolyline(cat, ink, ImDrawFlags.Closed, Math.Max(1.2f, side * .075f));
        draw.AddCircleFilled(P(-.14f, .017f), .055f * side, ink);
        draw.AddCircleFilled(P(.14f, .017f), .055f * side, ink);
    }

    private static void Car(ImDrawListPtr draw, float2 centre, float side, ImColor8 ink, bool cart)
    {
        float2 P(float x, float y) => centre + new float2(x, y) * side;
        float stroke = Math.Max(1.15f, side * .077f);
        if (cart)
        {
            // The open cabin and overhanging canopy must read at a single em.
            draw.AddLine(P(-.46f, -.34f), P(.32f, -.34f), ink, stroke);
            draw.AddLine(P(-.33f, -.34f), P(-.33f, .12f), ink, stroke);
            draw.AddLine(P(.13f, -.34f), P(.25f, .12f), ink, stroke);
            draw.AddLine(P(-.33f, -.03f), P(-.12f, -.03f), ink, stroke);
            draw.AddLine(P(.24f, .02f), P(.44f, .02f), ink, stroke);
        }
        else
        {
            Span<float2> body = stackalloc float2[]
            {
                P(-.44f, .12f), P(-.44f, -.08f), P(-.32f, -.08f), P(-.22f, -.28f),
                P(.15f, -.28f), P(.29f, -.08f), P(.45f, -.05f), P(.45f, .12f)
            };
            draw.AddPolyline(body, ink, ImDrawFlags.None, stroke);
        }
        draw.AddLine(P(-.44f, .12f), P(.45f, .12f), ink, stroke);
        for (int i = -1; i <= 1; i += 2)
        {
            var axle = P(.27f * i, .22f);
            draw.AddCircleFilled(axle, .12f * side, Backing);
            draw.AddCircle(axle, .11f * side, ink, 12, stroke);
        }
    }

    // A passenger and its vehicle can share a point. Adjacent carts can also be just one pixel apart.
    // Reserve disjoint click targets in expanding rings, first along the parking row, then above and below.
    private static float2 Place(Canvas h, float2 point, float2 top, float2 bottom, float2 half)
    {
        var min = top + half;
        var max = bottom - half;
        var anchor = new float2(Math.Clamp(point.X, min.X, max.X), Math.Clamp(point.Y, min.Y, max.Y));
        var step = half * 2 + new float2(1);
        var best = anchor;
        float distance = float.MaxValue;
        for (int r = 0; r * step.Y <= max.Y - min.Y || r * step.X <= max.X - min.X; r++)
        {
            for (int y = -r; y <= r; y++)
            {
                // Only the left and right edges remain on interior rows. Keep row-major order for ties.
                int stride = Math.Abs(y) == r ? 1 : 2 * r;
                for (int x = -r; x <= r; x += stride)
                {
                    float cost = x * x + 1.1f * y * y;
                    if (cost >= distance) continue;
                    var p = anchor + new float2(x * step.X, y * step.Y);
                    if (p.X < min.X || p.X > max.X || p.Y < min.Y || p.Y > max.Y || Overlaps(p, half)) continue;
                    best = p;
                    distance = cost;
                }
            }
            if (distance < float.MaxValue) break;
        }
        Occupied.Add((best, half));
        if (best != anchor || anchor != point)
        {
            h.Draw.AddLine(point, best, Muted, h.Stroke);
            h.Draw.AddCircleFilled(point, .1f * h.Em, Muted);
        }
        return best - h.Viewport;
    }

    private static bool Overlaps(float2 point, float2 half)
    {
        foreach (var (at, size) in CollectionsMarshal.AsSpan(Occupied))
            if (Math.Abs(point.X - at.X) < size.X + half.X && Math.Abs(point.Y - at.Y) < size.Y + half.Y)
                return true;
        return false;
    }
}
