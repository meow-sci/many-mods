// The way the craft is held on the rolling platform follows the sled of RhensSpaceLaunchCatapult
// (src/LaunchCatapult/Sled.cs): a Harmony prefix on Vehicle.PrepareWorker writes the held craft's state each frame with
// PhysicsStates.UpdateFromSurface and Situation.Landed, so the game keeps it on rails where it is put.
//
// MIT License
//
// Copyright (c) 2026 Rhen150
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
// documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
// rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
// persons to whom the Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
// Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
// WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
// COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;

/// <summary>
/// The rolling platform (docs/complex/integration.md, "Platform"). <see cref="PlatformRun"/> decides where it is; this
/// moves what stands on it, once a simulation step, from a prefix on <c>Vehicle.PrepareWorker</c> (main thread, after the
/// last step's results are in and before the vehicles' worker copies are made, when no physics worker runs):
/// <list type="bullet">
/// <item>The first call of a step advances the run by the step's length (any length: time compression), checks engines
/// and the rail ahead, and moves the platform's colliders in place (<see cref="SiteColliders.MovePlatform"/>).</item>
/// <item>The craft on the platform is held: its state is written with <c>UpdateFromSurface</c> as <c>Landed</c> at its
/// place on the deck for the end of the step, the way RhensSpaceLaunchCatapult's sled holds its craft (MIT). Nothing pushes
/// it, so it arrives exactly where it stood on the deck.</item>
/// <item>Everything else over the deck (kittens, debris) is shifted by the deck's step, so a kitten can walk about on it.</item>
/// </list>
/// Never throws into the game: a failure is counted and lets go of the craft. Allocates nothing per step.
/// </summary>
internal static class PlatformCarrier
{
    /// <summary>How far under the deck a body still counts as on it, and how high over it (metres).</summary>
    private const double Under = 1.5, Over = 130;

    /// <summary>Margin round the deck's outline for riders (a kitten's centre over the edge still rides).</summary>
    private const double RiderMargin = 0.4;

    /// <summary>Metres of rail kept clear beyond the braking distance.</summary>
    private const double ClearAhead = 3;

    private static double _stepTime = double.NaN;
    private static double _from, _to, _lastTo = double.NaN;
    private static bool _carry, _renderHeld;
    private static SiteFrame? _site;
    private static LaunchComplexSystem? _system;

    // The held craft: its centre of mass in the platform's axes, its attitude and the heading it had then.
    private static Vehicle? _craft;
    private static Vehicle? _departingCraft;
    private static double _craftAlong, _craftAcross, _craftZ, _craftHeading;
    private static doubleQuat _craftBody2Ccf;
    private static double3 _craftHeadingAxis;
    private static double _craftAxisHeading;
    private static bool _held, _capturePending;
    private static double _pendingTarget = double.NaN;
    private static Vehicle? _pendingCraft;

    public static bool Installed { get; private set; }

    public static int Failures { get; private set; }

    /// <summary>The craft on the platform (held while it rolls), or null.</summary>
    public static Vehicle? Craft => _craft is { IsDisposed: false } c ? c : null;

    /// <summary>Whether the craft is held this step (the platform rolls under it).</summary>
    public static bool Held => _held && Craft != null;

    /// <summary>Riders shifted with the deck in the last step that moved.</summary>
    public static int Riders { get; private set; }

    /// <summary>The last thing the platform said to the player: why it stopped, refused or arrived.</summary>
    public static string? Message
    {
        get => _message;
        private set { _message = value; _messageAt = Environment.TickCount64; }
    }

    private static string? _message;
    private static long _messageAt;

    /// <summary>
    /// What the window shows under the platform: the last line while it rolls, otherwise only for 15 s after it was said, so an
    /// old "At the pad" does not stay once the craft has gone or a launch has moved the platform.
    /// </summary>
    public static string? FreshMessage(LaunchComplexSystem system) =>
        _message != null && (system.Run?.State == RunState.Rolling || Environment.TickCount64 - _messageAt < 15000) ? _message : null;

    /// <summary>Steps on which the held craft was found off rails before it was written again (engines, a collision).</summary>
    public static int OffRails { get; private set; }

    public static void Install(Harmony harmony)
    {
        var target = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.PrepareWorker), [typeof(SimStep)])
            ?? throw new MissingMethodException("Vehicle.PrepareWorker(SimStep) is gone");
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(PlatformCarrier), nameof(BeforePrepareWorker)));
        Installed = true;
    }

    /// <summary>Forgets the craft and the step (a new world, the system stopping).</summary>
    public static void Reset()
    {
        PlatformEdits.Reset();
        _craft = null;
        _departingCraft = null;
        _held = false;
        _renderHeld = false;
        _capturePending = false;
        _pendingCraft = null;
        _pendingTarget = double.NaN;
        _stepTime = double.NaN;
        _lastTo = double.NaN;
        Message = null;
    }

    // ------------------------------------------------------------------ asking it to roll

    /// <summary>
    /// Sends the platform to rail distance <paramref name="target"/> with whatever craft stands on it; false and one line
    /// for the player when it may not go (the craft too big for the door, something on the rail). Main thread.
    /// </summary>
    public static bool TryGo(LaunchComplexSystem system, double target, out string? obstacle, Vehicle? known = null)
    {
        obstacle = null;
        if (!Installed) { obstacle = "The platform cannot move: its patch failed."; return false; }
        if (system.Run is not { } run || system.Layout is not { } layout || system.Moving is not { } moving) { obstacle = "No layout."; return false; }
        if (!system.TryGetSite(out SiteFrame site)) { obstacle = system.SiteObstacle; return false; }
        target = Math.Clamp(target, 0, run.Length);
        if (run.State == RunState.Rolling && run.Target == target) return true;
        if (run.State != RunState.Rolling && run.Distance == target) { obstacle = target == 0 ? "The platform is in the VAB." : "The platform is at the pad."; return false; }

        // known: the craft a loaded save had on it, found by id (just after a load its position may not be read yet).
        var craft = known ?? (run.State == RunState.Rolling ? Craft : FindCraft(site, layout, moving, run.Distance));
        if (craft != null && TooBig(craft, layout) is { } big)
        {
            obstacle = big;
            Message = obstacle;
            return false;
        }
        if (Obstacle(site, layout, moving, run.Distance, target, craft) is { } who)
        {
            obstacle = $"{who} is on the rail: the platform stays.";
            Message = obstacle;
            return false;
        }
        _pendingTarget = target;
        _pendingCraft = craft;
        _capturePending = true;
        Message = target >= run.Length ? "Rolling out to the pad." : target <= 0 ? "Rolling back to the VAB." : "Rolling.";
        return true;
    }

    /// <summary>Brakes to a halt where it can.</summary>
    public static void Stop(LaunchComplexSystem system, string why)
    {
        if (system.Run is not { } run || run.State != RunState.Rolling) return;
        _capturePending = false;
        run.Stop();
        Message = why;
    }

    /// <summary>
    /// Puts the platform at rail distance <paramref name="distance"/> at once, empty (a launch at a landmark of ours, the
    /// harness): nothing is carried along. The colliders follow at the next step.
    /// </summary>
    public static void Place(LaunchComplexSystem system, double distance)
    {
        if (system.Run is not { } run) return;
        PlatformEdits.Reset();
        _carry = false;
        _capturePending = false;
        _pendingCraft = null;
        _pendingTarget = double.NaN;
        _held = false;
        _renderHeld = false;
        _craft = null;
        _departingCraft = null;
        _message = null;
        run.Place(distance);
    }

    /// <summary>Clears any pending roll and holds the empty crawler for vehicle creation.</summary>
    public static void PlaceForLaunch(LaunchComplexSystem system, double distance)
    {
        bool rollingHere = system.Run is { State: RunState.Rolling } run && run.Distance == distance;
        Place(system, distance);
        if (rollingHere)
        {
            const string status = "Platform stopped in place for the new launch.";
            Message = status;
            TimedAlert.Create(status, Color.Cyan);
        }
    }

    /// <summary>The vehicle standing on the deck at <paramref name="distance"/> that the platform carries: not a kitten, centre over the deck, resting on it; the heaviest.</summary>
    internal static Vehicle? FindCraft(SiteFrame site, SiteLayout layout, MovingPose moving, double distance)
    {
        Vehicle? best = null;
        double bestMass = -1;
        double halfLength = layout.Platform.Length / 2, halfWidth = layout.Platform.Width / 2;
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false } vehicle || vehicle is KittenEva || !ReferenceEquals(vehicle.Parent, site.Body)) continue;
            var p = SiteProbe.Position(vehicle, site);
            moving.Local(distance, p.X, p.Y, out double along, out double across);
            if (Math.Abs(along) > halfLength || Math.Abs(across) > halfWidth) continue;
            double over = p.Z - layout.DeckZ;
            if (over < -1 || over > vehicle.BoundingSphereRadiusBody + 1) continue;
            double mass = vehicle.TotalMassPropsBody.Mass;
            if (mass > bestMass)
            {
                best = vehicle;
                bestMass = mass;
            }
        }
        return best;
    }

    /// <summary>Why a craft cannot go through the VAB's door (wider or taller than the layout allows), or null.</summary>
    private static string? TooBig(Vehicle craft, SiteLayout layout)
    {
        double radius = craft.BoundingSphereRadiusBody;
        double halfWidth = layout.Vab.CraftMaxWidth / 2;
        if (radius > layout.Vab.CraftMaxHeight / 2 + 1)
            return $"{craft.Id} is too tall for the VAB's door ({2 * radius:F0} m across, {layout.Vab.CraftMaxHeight:F0} m allowed).";
        // A bounding sphere wider than the door is only a hint: craft are tall and thin. Only the clearly too wide is refused.
        var half = craft.BoundingBoxHalfExtentsAsmb;
        double widest = Math.Max(Math.Max(half.X, half.Y), half.Z);
        double secondWidest = half.X + half.Y + half.Z - widest - Math.Min(Math.Min(half.X, half.Y), half.Z);
        if (secondWidest > halfWidth)
            return $"{craft.Id} is too wide for the VAB's door ({2 * secondWidest:F0} m, {layout.Vab.CraftMaxWidth:F0} m allowed).";
        return null;
    }

    /// <summary>
    /// The first vehicle under deck height in the platform's way between rail distances <paramref name="from"/> and
    /// <paramref name="to"/> (its outline swept along the rail), not riding it, or null. Main thread; allocates nothing.
    /// </summary>
    internal static string? Obstacle(SiteFrame site, SiteLayout layout, MovingPose moving, double from, double to, Vehicle? craft)
    {
        double halfLength = layout.Platform.Length / 2, halfWidth = layout.Platform.Width / 2;
        double lo = Math.Min(from, to), hi = Math.Max(from, to);
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false } vehicle || ReferenceEquals(vehicle, craft) || !ReferenceEquals(vehicle.Parent, site.Body)) continue;
            var p = SiteProbe.Position(vehicle, site);
            if (p.Z >= layout.DeckZ - Under) continue;          // on the deck or higher: it rides or is out of the way
            if (p.Z < layout.Platform.UndersideZ - 8) continue;
            // Where on the rail it would be met: its own distance along the path, found from the platform's place.
            moving.Local(from, p.X, p.Y, out double along, out double across);
            if (Math.Abs(across) > halfWidth + 2 * halfLength) continue;
            double d = from + along;
            for (int k = 0; k < 3; k++)
            {
                moving.Local(d, p.X, p.Y, out along, out across);
                d += along;
            }
            moving.Local(d, p.X, p.Y, out along, out across);
            if (Math.Abs(across) > halfWidth) continue;
            // In the swept outline: the deck's span reaches it between lo and hi.
            if (d + halfLength < lo - 0.01 || d - halfLength > hi + 0.01) continue;
            // Already under the deck where it stands now: it is not met (it was there first, or it is a rider below).
            moving.Local(from, p.X, p.Y, out double nowAlong, out double nowAcross);
            if (Math.Abs(nowAlong) <= halfLength && Math.Abs(nowAcross) <= halfWidth) continue;
            return vehicle.Id;
        }
        return null;
    }

    // ------------------------------------------------------------------ each step

    private static void BeforePrepareWorker(Vehicle __instance, SimStep simStep)
    {
        try
        {
            // The game prepares workers even while paused, so an edit can be ready without a new step timestamp.
            if (PlatformEdits.Pending) PlatformEdits.ApplyPending();
            double now = simStep.NextTime.Seconds();
            if (now != _stepTime)
            {
                _stepTime = now;
                BeginStep(simStep);
            }
            if (_carry) Carry(__instance, simStep);
        }
        catch
        {
            Failures++;
            _carry = false;
            _held = false;
        }
    }

    private static void BeginStep(SimStep simStep)
    {
        _carry = false;
        _renderHeld = false;
        var system = LaunchComplexSystem.Current;
        if (system?.Run is not { } run || system.Moving is not { } moving || system.Layout is not { } layout || !system.TryGetSite(out SiteFrame site))
            return;
        _system = system;
        _site = site;
        double dt = simStep.DeltaTime;
        system.Dish.Step(system, site, dt);

        // Placed elsewhere since the last step (a launch at a landmark, the harness): a jump, nothing rides it.
        bool jumped = !double.IsNaN(_lastTo) && run.Distance != _lastTo;
        if (jumped) _held = false;
        if (_departingCraft is { IsDisposed: true }) _departingCraft = null;

        if (_craft is { IsDisposed: true } lost)
        {
            Message = $"{lost.Id} was lost on the platform" + (run.State == RunState.Rolling ? "; it rolls on empty." : ".");
            system.Service?.RaiseLeftPlatform(lost.Id);
            _craft = null;
            _held = false;
        }

        if (_capturePending)
        {
            _capturePending = false;
            if (_pendingCraft is { IsDisposed: false } craft) Capture(craft, site, moving, run.Distance);
            else
            {
                _craft = null;
                _held = false;
            }
            run.Go(_pendingTarget);
            if (_craft != null) system.Service?.RaiseVehicleOnPlatform(_craft.Id);
        }

        if (Craft is { } standing && run.State != RunState.Rolling
            && SiteProbe.Position(standing, site).Z - layout.DeckZ > standing.BoundingSphereRadiusBody + 5)
        {
            Message = $"{standing.Id} lifted off.";
            system.Service?.RaiseLeftPlatform(standing.Id);
            _craft = null;
            _held = false;
        }

        if (run.State == RunState.Rolling)
        {
            if (Craft is { } c && _held && c.ComputeLiveThrust() > 0)
            {
                // Ignition hands the craft back to stock physics without interrupting the platform.
                _held = false;
                _departingCraft = c;
                Message = $"{c.Id} fired its engines.";
                system.Service?.RaiseLeftPlatform(c.Id);
                _craft = null;
            }
            double braking = run.Speed * run.Speed / (2 * run.Acceleration);
            double ahead = run.Distance + Math.Sign(run.Target - run.Distance) * (braking + ClearAhead + Math.Abs(run.Speed) * dt);
            ahead = Math.Clamp(ahead, Math.Min(run.Distance, run.Target), Math.Max(run.Distance, run.Target));
            if (run.Target != run.Distance && Obstacle(site, layout, moving, run.Distance, ahead, Craft) is { } who)
            {
                run.Stop();
                Message = $"{who} is on the rail: the platform stopped.";
            }
        }

        double from = run.Distance;
        var before = run.State;
        run.Advance(dt);
        _from = from;
        _to = run.Distance;
        _lastTo = _to;
        _carry = !jumped && _to != _from;
        _renderHeld = _held;
        if (!_carry) Riders = 0;
        SiteColliders.Current?.MovePlatform(moving, _to);

        if (before == RunState.Rolling && run.State != RunState.Rolling)
        {
            if (run.State == RunState.AtPad)
            {
                Message = Craft is { } c ? $"At the pad with {c.Id}." : "At the pad.";
                if (Craft is { } arrived) system.Service?.RaiseArrivedAtPad(arrived.Id);
            }
            else if (run.State == RunState.AtVab) Message = "In the VAB.";
            else Message ??= "Stopped.";
            _held = false;
        }
        else if (_carry) Riders = 0;
    }

    /// <summary>Remembers where the craft stands on the deck: its centre of mass in the platform's axes and its attitude.</summary>
    private static void Capture(Vehicle craft, SiteFrame site, MovingPose moving, double distance)
    {
        var ps = craft.GetPhysicsStatesMutable();
        if (ReferenceEquals(craft, _departingCraft)) _departingCraft = null;
        _craft = craft;
        _held = false;
        if (!ps.Origin.BubFrame.IsCcf()) return;           // not near the ground: it is not carried
        double3 com = ps.Origin.PositionBub + ps.Kinematic.PositionPhys;
        double3 p = site.FromCcf(com);
        moving.Local(distance, p.X, p.Y, out _craftAlong, out _craftAcross);
        _craftZ = p.Z;
        _craftBody2Ccf = ps.Kinematic.Body2Phys;
        system_rail(distance, out _craftHeading);
        double3 up = BodyUp(_craftBody2Ccf, site);
        _craftHeadingAxis = Math.Abs(up.X) < 0.9 ? double3.UnitX : double3.UnitY;
        var direction = site.DirectionFromCcf(_craftHeadingAxis.Transform(_craftBody2Ccf));
        _craftAxisHeading = Math.Atan2(direction.Y, direction.X);
        _held = true;
        OffRails = 0;

        static void system_rail(double d, out double heading)
        {
            LaunchComplexSystem.Current!.Rail!.PlatformPrecise(d, out _, out _, out heading);
        }
    }

    private static void Carry(Vehicle vehicle, SimStep simStep)
    {
        // A launched craft must not be moved by the generic deck-rider path after release, even on coast.
        if (ReferenceEquals(vehicle, _departingCraft)) return;
        if (_site is not { } site || _system?.Moving is not { } moving || _system.Layout is not { } layout) return;
        var ps = vehicle.GetPhysicsStatesMutable();
        if (!ps.Origin.BubFrame.IsCcf()) return;
        var body = site.Body;
        if (_held && ReferenceEquals(vehicle, _craft))
        {
            if (!ps.Props.Situation.IsOnRails()) OffRails++;
            moving.FromLocal(_to, _craftAlong, _craftAcross, out double x, out double y);
            _system.Rail!.PlatformPrecise(_to, out _, out _, out double heading);
            var q = _craftBody2Ccf.Concatenate(doubleQuat.CreateFromAxisAngle(site.UpCcf, heading - _craftHeading));
            ps.UpdateFromSurface(simStep.NextTime, body, site.ToCcf(new double3(x, y, _craftZ)), q, Situation.Landed);
            return;
        }

        // Anything else over the deck where it was at the start of the step rides with it.
        double3 ccf = ps.Origin.PositionBub + ps.Kinematic.PositionPhys;
        double3 p = site.FromCcf(ccf);
        if (p.Z < layout.DeckZ - Under || p.Z > layout.DeckZ + Over) return;
        moving.Local(_from, p.X, p.Y, out double along, out double across);
        if (Math.Abs(along) > layout.Platform.Length / 2 + RiderMargin || Math.Abs(across) > layout.Platform.Width / 2 + RiderMargin) return;
        moving.Carry(_from, _to, p.X, p.Y, out double cx, out double cy, out double turn);
        double3 moved = site.ToCcf(new double3(cx, cy, p.Z));
        Riders++;
        if (ps.Props.Situation.IsOnRails())
        {
            var q = ps.Kinematic.Body2Phys.Concatenate(doubleQuat.CreateFromAxisAngle(site.UpCcf, turn));
            ps.UpdateFromSurface(simStep.NextTime, body, moved, q, ps.Props.Situation);
            return;
        }
        ps.Kinematic.PositionPhys = moved - ps.Origin.PositionBub;
    }

    // ------------------------------------------------------------------ for drawing and tests

    /// <summary>The visible deck pose in this viewport. The game's physics prepares the next step before drawing
    /// and the camera may use a different position from the craft's orbit. While carrying a craft, including the
    /// last moving step, reconstruct the deck's rigid pose from the exact visible centre and heading of that craft.</summary>
    public static (double Distance, PlatformPose Pose) DrawnPose(LaunchComplexSystem system, SiteFrame site, Camera camera, bool measureDistance = false)
    {
        var run = system.Run!;
        var moving = system.Moving!;
        if (!_renderHeld || Craft is not { } craft) return (run.Distance, moving.AtDistance(run.Distance));

        double3 seen = site.FromEgo(camera.GetPositionEgo(craft), camera);
        PlatformPose pose = PlatformPose.FromCarriedPoint(seen.X, seen.Y, seen.Z - _craftZ,
            DrawnHeading(craft, site), _craftAlong, _craftAcross);
        // Rail distance is a readout, not the visual transform: the native rendered centre can be slightly
        // off the centre line when a following camera uses the next step's relative position.
        if (!measureDistance) return (run.Distance, pose);
        double distance = run.Distance;
        for (int k = 0; k < 3; k++)
        {
            moving.Local(distance, pose.X, pose.Y, out double along, out _);
            distance += along;
        }
        return (Math.Clamp(distance, 0, run.Length), pose);
    }

    private static double DrawnHeading(Vehicle craft, SiteFrame site)
    {
        var body2Ccf = craft.Body2Cce.Concatenate(site.Body.GetCce2Ccf());
        var direction = site.DirectionFromCcf(_craftHeadingAxis.Transform(body2Ccf));
        return _craftHeading + Math.IEEERemainder(Math.Atan2(direction.Y, direction.X) - _craftAxisHeading, 2 * Math.PI);
    }

    public static double DrawnDistance(LaunchComplexSystem system, SiteFrame site) =>
        DrawnPose(system, site, Program.MainViewport.GetCamera(), measureDistance: true).Distance;

    /// <summary>Diagnostics sampled from the same viewport and pose that drew the deck.</summary>
    internal static (double Along, double Across, double Up, double Turn)? RenderedOffset(SiteFrame site, Camera camera, PlatformPose pose)
    {
        if (!_renderHeld || Craft is not { } craft) return null;
        var seen = site.FromEgo(camera.GetPositionEgo(craft), camera);
        pose.Local(seen.X, seen.Y, out double along, out double across);
        double turn = Math.IEEERemainder(DrawnHeading(craft, site) - pose.Heading, 2 * Math.PI) * 180 / Math.PI;
        return (along - _craftAlong, across - _craftAcross, seen.Z - _craftZ - pose.HeightOffset, turn);
    }

    /// <summary>
    /// How the craft stands on the deck now against where it stood when the roll began: metres along, across and up, the
    /// tilt of its up axis from the site's up in degrees, and its heading change against the platform's in degrees.
    /// </summary>
    public static (double Along, double Across, double Up, double Tilt, double Turn)? CraftOffset(LaunchComplexSystem system, SiteFrame site)
    {
        if (Craft is not { } craft || system.Moving is not { } moving || system.Rail is not { } rail) return null;
        var ps = craft.GetPhysicsStatesMutable();
        if (!ps.Origin.BubFrame.IsCcf()) return null;
        double3 p = site.FromCcf(ps.Origin.PositionBub + ps.Kinematic.PositionPhys);
        double d = system.Run!.Distance;
        moving.Local(d, p.X, p.Y, out double along, out double across);
        rail.PlatformPrecise(d, out _, out _, out double heading);
        var q = ps.Kinematic.Body2Phys;
        // The craft's up: the body axis that was most nearly up when it was captured.
        double3 axis = BodyUp(_craftBody2Ccf, site);
        double3 upNow = site.DirectionFromCcf(axis.Transform(q));
        double tilt = Math.Acos(Math.Clamp(upNow.Z, -1, 1)) * 180 / Math.PI;
        // Heading: a body axis across the up axis, now against then, less the platform's turn.
        double3 side = Math.Abs(axis.X) < 0.9 ? new double3(1, 0, 0) : new double3(0, 1, 0);
        double3 then = site.DirectionFromCcf(side.Transform(_craftBody2Ccf)), now = site.DirectionFromCcf(side.Transform(q));
        double turn = (Math.Atan2(now.Y, now.X) - Math.Atan2(then.Y, then.X) - (heading - _craftHeading)) * 180 / Math.PI;
        turn = Math.IEEERemainder(turn, 360);
        return (along - _craftAlong, across - _craftAcross, p.Z - _craftZ, tilt, turn);
    }

    private static double3 BodyUp(doubleQuat body2Ccf, SiteFrame site)
    {
        double3 best = new(1, 0, 0);
        double most = double.MinValue;
        Span<double3> axes = [new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)];
        foreach (var a in axes)
        {
            double up = site.DirectionFromCcf(a.Transform(body2Ccf)).Z;
            if (up > most)
            {
                most = up;
                best = a;
            }
        }
        return best;
    }
}
