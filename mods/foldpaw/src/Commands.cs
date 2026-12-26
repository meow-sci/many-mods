using System.Text.Json;
using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static class Commands
{
    [AgentCommand("foldpaw.kitten", Summary = "Take control of an EVA kitten or request EVA from the startup Rocket.")]
    internal static string Kitten()
    {
        if (Program.ControlledVehicle is KittenEva { IsDisposed: false } controlled)
            return JsonSerializer.Serialize(new { kitten = controlled.Id });
        Vehicle? rocket = null;
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is KittenEva { IsDisposed: false } kitten)
            {
                Program.ControlledVehicle = kitten;
                Program.MainViewport.BaseCamera.SetFollow(kitten, tidalLocking: false, changeControl: false, alert: false);
                return JsonSerializer.Serialize(new { kitten = kitten.Id });
            }
            if (item is Vehicle { Id: "Rocket" } v) rocket = v;
        }
        if (rocket != null)
            foreach (var zone in rocket.Parts.EnsureHabitatZones())
                foreach (var seat in zone.Seats)
                    if (seat.AssignedKittenHash != KeyHash.Zero)
                        return JsonSerializer.Serialize(new { eva = EVADoor.PerformEvaForSeat(rocket, seat).ToString() });
        throw new ArgumentException("No available EVA or crewed Rocket.");
    }

    [AgentCommand("foldpaw.second", Summary = "Request another crew member for a two-owner test.")]
    internal static string Second()
    {
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
            if (item is Vehicle { IsDisposed: false } host && host is not KittenEva)
                foreach (var zone in host.Parts.EnsureHabitatZones())
                    foreach (var seat in zone.Seats)
                        if (seat.AssignedKittenHash != KeyHash.Zero)
                        {
                            var name = Universe.KittenRoster.Find(seat.AssignedKittenHash)!.Name;
                            return JsonSerializer.Serialize(new { kitten = name, eva = EVADoor.PerformEvaForSeat(host, seat).ToString() });
                        }
        throw new ArgumentException("No second crew member available.");
    }

    [AgentCommand("foldpaw.equip", Summary = "Equip or stow the projector.", Params = ["enabled:bool"])]
    internal static string Equip(string parameters)
    {
        using var args = JsonDocument.Parse(parameters);
        Mod.Equip(!args.RootElement.TryGetProperty("enabled", out var on) || on.GetBoolean());
        return State();
    }

    [AgentCommand("foldpaw.clear", Summary = "Clear the current kitten’s gates on this channel.")]
    internal static string Clear()
    {
        Mod.Clear();
        return State();
    }

    [AgentCommand("foldpaw.fire", Summary = "Aim at a ground point relative to the kitten and fire.",
        Params = ["east:number - metres", "north:number - metres"])]
    internal static string Fire(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var body = Mod.Body ?? throw new ArgumentException("Equip first.");
        (Mod.Owner ?? throw new ArgumentException("Equip first.")).GetPhysicsStates().GetStatesCcf(out var pos, out _, out _);
        var up = pos.Normalized();
        var east = double3.NormalizeOrZero(double3.Cross(double3.UnitZ, up));
        var north = double3.Cross(up, east);
        var dir = (pos + east * doc.RootElement.GetProperty("east").GetDouble()
            + north * doc.RootElement.GetProperty("north").GetDouble()).Normalized();
        var gate = Placement.OnGround(body, pos, dir * Placement.Surface(body, dir));
        if (gate != null) Mod.Fire(gate.Value);
        return State();
    }

    [AgentCommand("foldpaw.launch", Summary = "Give the kitten a test velocity towards a gate, then let KSA simulate.",
        Params = ["pink:bool", "speed:number", "up:number"])]
    internal static string Launch(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var args = doc.RootElement;
        var surface = (args.GetProperty("pink").GetBoolean() ? Mod.Current?.Pink : Mod.Current?.Yellow)?.Resolve()
            ?? throw new ArgumentException("Place the target first.");
        var kitten = (KittenEva)Program.ControlledVehicle!;
        kitten.GetPhysicsStates().GetStatesCcf(out var pos, out _, out _);
        var gate = surface.Gate;
        var d = gate.Center - pos;
        var flat = double3.NormalizeOrZero(d - gate.Up * double3.Dot(gate.Up, d));
        var velocity = flat * args.GetProperty("speed").GetDouble() + gate.Up * args.GetProperty("up").GetDouble();
        if (!(velocity.Length() <= 60) || !Traversal.Launch(kitten, velocity + surface.SpeedAt(pos)))
            throw new ArgumentException("Test impulse unavailable.");
        return State();
    }

    [AgentCommand("foldpaw.options", Summary = "Toggle the same settings window as Mods > Foldpaw.")]
    internal static string OptionsWindow()
    {
        Options.Toggle();
        return State();
    }

    // Project native handle locations for pointer tests. No synthetic grabs or gate edits.
    [AgentCommand("foldpaw.handle", Summary = "Screen coordinates on a native portal gizmo and along its drag.",
        Params = ["axis:number - 0, 1 or 2", "amount:number - pixels for arrows or degrees for rings"])]
    internal static string Handle(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var gizmo = Adjust.Gizmo ?? throw new ArgumentException("Select a gizmo first.");
        var segment = gizmo.Segment(doc.RootElement.GetProperty("axis").GetInt32());
        double amount = doc.RootElement.GetProperty("amount").GetDouble();
        var camera = Program.MainViewport.GetCamera();
        double length = gizmo.Length;
        float2 Project(double3 offset) => camera.EgoToScreen(segment.PositionEgo + offset.Transform(segment.Body2Cce));
        float2 from, to;
        if (gizmo.Tool == Tool.Rotate)
        {
            float2 Ring(double angle) => Project(new double3(0, Math.Cos(angle), Math.Sin(angle)) * (length * .70));
            from = Ring(Math.PI / 4);
            to = Ring(Math.PI / 4 + amount * Math.PI / 180);
        }
        else
        {
            from = Project(double3.UnitX * (length * .79));
            var delta = from - camera.EgoToScreen(segment.PositionEgo);
            to = from + delta * ((float)amount / delta.Length());
        }
        return JsonSerializer.Serialize(new { x = (int)Math.Round(from.X), y = (int)Math.Round(from.Y),
            endX = (int)Math.Round(to.X), endY = (int)Math.Round(to.Y) });
    }

    [AgentCommand("foldpaw.state", Summary = "Pair, crossing diagnostics and current physics state.")]
    internal static string State()
    {
        var readout = Adjust.Gizmo?.Readout;
        double3 pos = default, vel = default;
        double? Distance(Mount? mount) => mount?.Resolve() is { } surface && surface.Body == Mod.Body
            ? (surface.Gate.Center - pos).Length() : null;
        doubleQuat attitude = default;
        if (Program.ControlledVehicle is KittenEva { IsDisposed: false } kitten)
            kitten.GetPhysicsStates().GetStatesCcf(out pos, out vel, out attitude);
        return JsonSerializer.Serialize(new
        {
            equipped = Mod.Enabled, pink = Mod.Pink != null, yellow = Mod.Yellow != null,
            body = Mod.Body?.Id, pinkHost = Mod.Current?.Pink?.VehicleId, yellowHost = Mod.Current?.Yellow?.VehicleId,
            pinkBody = Mod.Current?.Pink?.Resolve()?.Body.Id, yellowBody = Mod.Current?.Yellow?.Resolve()?.Body.Id,
            channels = Mod.Pairs.Count, channel = Mod.Channel, firstOwner = Mod.Current?.PinkOwner, secondOwner = Mod.Current?.YellowOwner,
            firstColor = Lamp.For(Mod.Channel).Name, secondColor = Lamp.For(Mod.Channel).Name,
            nextRim = Lamp.Rim(Mod.NextPink), editingRim = Adjust.EditingFirst is bool first ? Lamp.Rim(first) : null,
            tabX = (int)Hud.Channels[0].X, tab0Y = (int)Hud.Channels[0].Y, tab1Y = (int)Hud.Channels[1].Y,
            tab2Y = (int)Hud.Channels[2].Y, tab3Y = (int)Hud.Channels[3].Y,
            gripX = (int)Hud.Grip.X, gripY = (int)Hud.Grip.Y, hudScale = Options.HudScale,
            resizeX = (int)Hud.Resize.X, resizeY = (int)Hud.Resize.Y,
            modeX = (int)Hud.Mode.X, modeY = (int)Hud.Mode.Y, perpendicular = Options.Perpendicular,
            presetX = (int)Hud.Preset.X, applyX = (int)Hud.Apply.X,
            channelCount = ChannelColors.Palette.Length,
            size = Program.ControlledVehicle is KittenEva ? Mod.SizeFor(Mod.Channel) : (float?)null,
            minusX = (int)Hud.Smaller.X, plusX = (int)Hud.Larger.X, sizeY = (int)Hud.Larger.Y,
            adjusting = Adjust.Open, tool = Adjust.Active.ToString(), value = Adjust.Value,
            editingFirst = Adjust.EditingFirst, canSwitch = Adjust.CanSwitch,
            ring = Adjust.Open && Adjust.Gizmo == null,
            grabbed = Adjust.Gizmo?.Grabbed, hover = Adjust.Gizmo?.Hover,
            axisX = readout?.X, axisY = readout?.Y, axisZ = readout?.Z,
            translateX = (int)Adjust.Translate.X, translateY = (int)Adjust.Translate.Y,
            rotateX = (int)Adjust.Rotate.X, rotateY = (int)Adjust.Rotate.Y,
            switchX = (int)Adjust.Switch.X, switchY = (int)Adjust.Switch.Y,
            scaleX = (int)Adjust.Scale.X, scaleY = (int)Adjust.Scale.Y,
            options = Options.Open, duration = Options.Duration, transparency = Options.Transparency,
            enableX = (int)Options.EnableSwitch.X, enableY = (int)Options.EnableSwitch.Y,
            timeX = (int)Options.TimeSlider.X, alphaX = (int)Options.AlphaSlider.X, timeY = (int)Options.TimeSlider.Y, alphaY = (int)Options.AlphaSlider.Y,
            defaultsX = (int)Options.Defaults.X, defaultsY = (int)Options.Defaults.Y,
            closing = Mod.Closing.Count, reveal = Mod.Current?.Pink?.Reveal,
            pinkScale = Mod.Current?.Pink?.Scale, yellowScale = Mod.Current?.Yellow?.Scale,
            pinkNormal = Mod.Pink is { } gate ? double3.Dot(gate.Normal, gate.Center.Normalized()) : (double?)null,
            nextPink = Mod.NextPink, crossings = Mod.Crossings, entry = Mod.LastEntry, traveller = Mod.LastTraveller,
            before = Mod.LastEntrySpeed, after = Mod.LastExitSpeed, speed = vel.Length(),
            speedError = Math.Abs(Mod.LastExitSpeed - Mod.LastEntrySpeed),
            pinkDistance = Distance(Mod.Current?.Pink), yellowDistance = Distance(Mod.Current?.Yellow),
            altitude = Mod.Body is { } body ? pos.Length() - Placement.Surface(body, pos.Normalized()) : 0,
            views = GateViews.LiveCount, native = GateViews.NativeReady, viewProblem = GateViews.Problem,
            clipping = ClipShaders.Ready, echoes = GateViews.EchoCount, hand = Projector.TryGetMuzzle(out _), handProblem = Projector.Failure,
            pickProblem = SurfacePick.Failure, pinkOffset = Mod.Pink?.StandOff, yellowOffset = Mod.Yellow?.StandOff,
            pinkUp = Mod.Pink is { } p ? double3.Dot(p.Up, (-double3.UnitZ).Transform(attitude)) : (double?)null,
            pinkAltitude = Mod.Current?.Pink?.Resolve() is { Gate: var g, Body: var world } ? g.Center.Length() - Placement.Surface(world, g.Center.Normalized()) : (double?)null,
            fault = Mod.Fault
        });
    }
}
