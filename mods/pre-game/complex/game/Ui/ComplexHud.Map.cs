using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.PreGame.Complex.Core;
using System.Runtime.InteropServices;

namespace MeowSci.PreGame.Complex.Ui;

internal static partial class ComplexHud
{
    private static readonly ImColor8 MapGround = new(6, 16, 25, 134), Road = new(175, 198, 211, 148),
        Shell = new(161, 203, 215, 220), Wash = new(121, 196, 213, 33), Grid = new(191, 222, 233, 18),
        Ice = new(154, 207, 255, 255), Lilac = new(218, 194, 255, 255), Backing = new(3, 12, 19, 245);

    private static readonly List<(float2 Centre, float2 Half)> Occupied = [];
    private static readonly float2[] RailSamples = new float2[17];
    private static RailPath? _sampledRail;

    /// <summary>North up. Every point, including a passenger and the moving platform, uses one site-metre projection.</summary>
    private static void Map(Canvas h, LaunchComplexSystem system)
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
        void Label(SitePoint p, float x, float y, ImString label)
        {
            var mid = At(p) + new float2(x, y) * em;
            float size = .73f * em;
            var font = h.Font;
            var pos = mid - font.CalcTextSizeA(size, float.MaxValue, 0, label) / 2;
            Occupied.Add((mid, mid - pos));
            draw.AddText(font, size, pos + new float2(1), ImColor8.Black, label);
            draw.AddText(font, size, pos, Muted, label);
        }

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
                Label(control.Centre, -2.55f, -.72f, "CONTROL"u8);
            }
            if (layout.Domes.TryGetValue("crew", out var crew))
            {
                Ring(crew.Centre, crew.Radius);
                Label(crew.Centre, -1.32f, 1.08f, "CREW"u8);
            }
            if (layout.Domes.TryGetValue("science", out var science))
            {
                Ring(science.Centre, science.Radius);
                Label(science.Centre, -.25f, 1.58f, "SCIENCE"u8);
            }
            Label(layout.Vab.Centre, 0, -1.36f, "SIMON’S SHED"u8);
            var pad = layout.Rail.Pad;
            draw.AddCircle(At(pad), metre * (float)layout.Pad.BermRadius, Road, 32, stroke);
            Ring(pad, layout.Pad.Radius);
            for (int i = 0; i < layout.Pad.Tanks.Count; i++)
            {
                var tank = layout.Pad.Tanks[i];
                Ring(tank.Centre, tank.Radius);
            }
            draw.AddLine(At(pad), Point(layout.Pad.TrenchEast, pad.Y), Road, stroke);
            Label(pad, 2.5f, 0, "LC-1"u8);
            Railway(system, h, origin, metre);

            var dish = layout.Dish;
            Ring(dish.Centre, dish.ClearRadius);
            Ring(dish.Centre, dish.TowerRadius);
            Label(dish.Centre, 1.9f, 0, "DISH"u8);

            if (layout.Proving is { } proving)
            {
                Path(proving.Main, true, Shell);
                Path(proving.Inner, false, Road);
                Path(proving.Link, false, Road);
                Path(proving.Outer, false, Road);
                Label(proving.Area.Centre, 0, 1.75f, "JAZZY"u8);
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
                Label(engines.Centre, 0, .86f, "ENGINES"u8);
            }

            h.Text(16.73f, 3.21f, .68f, Muted, "N"u8, centred: true);
            draw.AddTriangleFilled(h.P(16.73f, 2.23f), h.P(16.52f, 2.83f), h.P(16.94f, 2.83f), Muted);
            var kittens = ComplexActions.Kittens(system);
            var rovers = ComplexActions.Rovers(system);
            int carts = 0;
            for (int i = 0; i < rovers.Count; i++)
                if (rovers[i].IsCart) carts++;
            Cat(draw, h.P(1.33f, 2.82f), em, Mint);
            h.Text(2.04f, 2.82f, .84f, Mint, $"{kittens.Count}");
            Car(draw, h.P(3.93f, 2.82f), em, Ice, false);
            h.Text(4.65f, 2.82f, .84f, Ice, $"{rovers.Count - carts}");
            Car(draw, h.P(6.53f, 2.82f), em, Lilac, true);
            h.Text(7.24f, 2.82f, .84f, Lilac, $"{carts}");
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(h.P(.75f, 2.27f), h.P(9.25f, 3.37f)))
                ImGui.SetTooltip($"Kittens {kittens.Count}   •   Rovers {rovers.Count - carts}   •   Golf carts {carts}");
            Occupied.Add((h.P(5, 2.82f), new float2(4.25f, .55f) * em));
            Occupied.Add((h.P(16.73f, 2.9f), new float2(.4f, .78f) * em));

            // Place all icons and draw leaders first so no line crosses an ear or wheel.
            var cat = new float2(.66f * em);
            var car = new float2(.58f, .44f) * em;
            for (int i = 0; i < kittens.Count; i++)
            {
                var kitten = kittens[i];
                Markers[kitten.Name] = Place(h, Point(kitten.Position.X, kitten.Position.Y), top, bottom, cat);
            }
            for (int i = 0; i < rovers.Count; i++)
            {
                var rover = rovers[i];
                Rovers[rover.Id] = Place(h, Point(rover.Position.X, rover.Position.Y), top, bottom, car);
            }
            if (kittens.Count == 0 && rovers.Count == 0) return;

            // One shared ID scope per marker kind. Each button still hashes its own live name or vehicle id.
            ImGui.BeginDisabled(KSA.Program.IsEditorOpen);
            ImGui.PushID((int)Command.Switch);
            for (int i = 0; i < kittens.Count; i++)
            {
                var kitten = kittens[i];
                var at = Markers[kitten.Name] + h.Viewport;
                bool hot = Marker(at, cat, Command.Switch, kitten.Name, kitten.Aboard);
                draw.AddCircleFilled(at, cat.X, Backing, 24);
                if (hot) draw.AddCircle(at, cat.X, Ink, 24, stroke);
                Cat(draw, at, 2 * cat.X, hot ? Ink : kitten.Controlled ? Gold : Mint);
            }
            ImGui.PopID();
            ImGui.PushID((int)Command.SwitchRover);
            for (int i = 0; i < rovers.Count; i++)
            {
                var rover = rovers[i];
                var at = Rovers[rover.Id] + h.Viewport;
                bool hot = Marker(at, car, Command.SwitchRover, rover.Id);
                draw.AddRectFilled(at - car, at + car, Backing, .23f * em);
                if (hot) draw.AddRect(at - car, at + car, Ink, .23f * em);
                Car(draw, at, em, hot ? Ink : rover.Controlled ? Gold : rover.IsCart ? Lilac : Ice, rover.IsCart);
            }
            ImGui.PopID();
            ImGui.EndDisabled();
        }
        finally { ImGui.PopClipRect(); }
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

    private static bool Marker(float2 at, float2 half, Command action, string id, string? aboard = null)
    {
        ImGui.SetCursorScreenPos(at - half);
        if (ImGui.InvisibleButton(id, half * 2)) Request(action, id);
        bool hot = ImGui.IsItemHovered();
        if (hot)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (aboard != null) ImGui.SetTooltip($"{id} aboard {aboard}   •   Control {aboard}");
            else ImGui.SetTooltip($"Control {id}");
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
