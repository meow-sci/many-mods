using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Carts;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Harness command for the golf carts (docs/game-tests.md, complex-carts).</summary>
internal static class CartAgentCommands
{
    [AgentCommand("complex.carts",
        Summary = "The site's golf carts (integration.md, \"Carts\"). Without `do`: problem, message, the carts placed in this world, "
            + "counts (madeAgain, stoodUp, switchedOn, charged) and each cart: vehicle, pos and its place in site metres, offBay metres, "
            + "speed, seats and their local offsets, seated kittens, controlled, charge (0 to 1), axesUp (x near 1 standing upright), tiltDeg. `do`: `return` (as the "
            + "window's button), `board` (the controlled EVA kitten gets into `cart` as the menu's Drive does), `leave` (the kitten in `cart` "
            + "gets out as the game's EVA button does), `move` (`cart` set down still at `at` [x, y, z] facing `yaw` degrees: a test jump), "
            + "`reset` (every cart vehicle removed and nothing placed: they are made again when a vehicle is near).",
        Params = ["do:string - return, board, leave, move, reset", "cart:string - a cart's data id (admin-0 ...)", "at:array - [x, y, z]",
            "yaw:number - degrees from east, counter-clockwise"])]
    internal static string Carts(string parameters)
    {
        var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters).RootElement;
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        var scene = system.Scene ?? throw new InvalidOperationException("no scene");
        string? what = p.TryGetProperty("do", out var d) ? d.GetString() : null;
        string? cartId = p.TryGetProperty("cart", out var c) ? c.GetString() : null;
        Core.SceneCart? cart = null;
        foreach (var item in scene.Carts) if (item.Id == cartId) cart = item;
        string? done = null;
        switch (what)
        {
            case null: break;
            case "return": CartFleet.RequestReturn(); done = "requested"; break;
            case "reset": done = $"{CartFleet.RemoveAll(system)} removed"; break;
            case "board":
            {
                var vehicle = Need(cart, cartId);
                if (Program.ControlledVehicle is not KittenEva kitten) throw new InvalidOperationException("no EVA kitten in control");
                var door = CartFleet.DoorFor(vehicle, kitten) ?? throw new InvalidOperationException("no door to a free seat within boarding reach");
                CartFleet.Board(kitten, vehicle, door);
                done = $"{kitten.Id} boards {vehicle.Id}";
                break;
            }
            case "leave": done = CartFleet.Leave(Need(cart, cartId)); break;
            case "move":
            {
                var vehicle = Need(cart, cartId);
                var at = p.GetProperty("at");
                double yaw = p.TryGetProperty("yaw", out var y) ? y.GetDouble() * Math.PI / 180 : 0;
                CartFleet.MoveTo(site, vehicle, new double3(at[0].GetDouble(), at[1].GetDouble(), at.GetArrayLength() > 2 ? at[2].GetDouble() : 0), yaw);
                done = "moved";
                break;
            }
            default: throw new ArgumentException($"do \"{what}\" is not return, board, leave, move or reset");
        }
        var carts = new JsonArray();
        foreach (var item in scene.Carts)
        {
            var row = new JsonObject { ["id"] = item.Id, ["colour"] = item.Colour, ["placed"] = System.Linq.Enumerable.Contains(CartFleet.PlacedIds, item.Id) };
            CartFleet.TryPlaceOf(system, item, out var home, out double homeYaw);
            row["home"] = new JsonArray(R(home.X), R(home.Y), R(home.Z), R(homeYaw * 180 / Math.PI));
            if (CartFleet.Find(item) is { } v)
            {
                var pos = SiteProbe.Position(v, site);
                var up = SiteProbe.AxesUp(v, site);
                int seated = 0;
                var seats = new JsonArray();
                foreach (IVASeat s in v.Parts.Modules.Get<IVASeat>())
                {
                    if (s.AssignedKittenHash != KeyHash.Zero) seated++;
                    double3 at = s.PositionAsmb;
                    seats.Add(new JsonArray(R(at.X), R(at.Y), R(at.Z)));
                }
                row["vehicle"] = v.Id;
                row["body"] = v.Parts.Root?.Template.Id;
                row["pos"] = new JsonArray(R(pos.X), R(pos.Y), R(pos.Z));
                row["offBay"] = R(Math.Sqrt((pos.X - home.X) * (pos.X - home.X) + (pos.Y - home.Y) * (pos.Y - home.Y)));
                row["speed"] = R(SiteProbe.GroundVelocity(v, site).Length());
                row["seated"] = seated;
                row["seats"] = seats.Count;
                row["seatOffsets"] = seats;
                row["controlled"] = ReferenceEquals(v, Program.ControlledVehicle);
                row["charge"] = R(CartFleet.ChargeOf(v));
                row["axesUp"] = new JsonArray(R(up.X), R(up.Y), R(up.Z));
                row["tiltDeg"] = R(Math.Acos(Math.Clamp(up.X, -1, 1)) * 180 / Math.PI);
                row["situation"] = v.Situation.ToString();
            }
            carts.Add(row);
        }
        int vehicles = 0;
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
            if (item is Vehicle { IsDisposed: false } v && CartFleet.CartIdOf(v.Id) != null) vehicles++;
        return new JsonObject
        {
            ["done"] = done,
            ["vehicles"] = vehicles,
            ["doublesRemoved"] = CartFleet.DoublesRemoved,
            ["held"] = CartFleet.Held,
            ["problem"] = CartFleet.Problem,
            ["message"] = CartFleet.Message,
            ["returnPending"] = CartFleet.ReturnPending,
            ["returnMessage"] = CartFleet.ReturnMessage,
            ["returnIsError"] = CartFleet.ReturnIsError,
            ["lastReturn"] = CartFleet.LastReturn is { } returned ? new JsonObject
            {
                ["moved"] = returned.Moved,
                ["recreated"] = returned.Recreated,
                ["alreadyParked"] = returned.AlreadyParked,
                ["busy"] = returned.Busy,
                ["failed"] = returned.Failed,
                ["guarded"] = returned.Guarded,
            } : null,
            ["placed"] = CartFleet.PlacedIds.Count,
            ["stoodUp"] = CartFleet.StoodUp,
            ["switchedOn"] = CartFleet.SwitchedOn,
            ["charged"] = CartFleet.Charged,
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["carts"] = carts,
        }.ToJsonString();
    }

    private static Vehicle Need(Core.SceneCart? cart, string? id) =>
        cart == null ? throw new ArgumentException($"no cart \"{id}\" in the scene")
        : CartFleet.Find(cart) ?? throw new InvalidOperationException($"cart \"{id}\" is not a vehicle (yet)");

    private static double R(double v) => double.IsFinite(v) ? Math.Round(v, 3) : -1;
}
