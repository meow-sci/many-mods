using System;
using System.Collections.Generic;
using System.IO;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Complex.Drawing;
using MeowSci.PreGame.Complex.Launch;
using MeowSci.PreGame.Complex.Ui;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Complex.Carts;

/// <summary>
/// The site's golf carts (docs/complex/integration.md, "Carts"). The carts are data: <c>carts</c> of the scene files name
/// a saved craft, a bay or a position, and a colour. When a vehicle under control first comes within
/// <see cref="PlaceReach"/> of the site, each cart not placed before in this world is made as a real landed vehicle in
/// its place, one per frame, and remembered in the save, so it is never made twice; the props it stands in for are no
/// longer drawn there. The carts are rovers of the rovers system, reached only through <see cref="IRoverService"/>: they
/// park on rails at rest, the player drives them with the rover keys. A kitten gets in with the game's own board key at a
/// door, or "Drive" in a cart's right click menu; the cart is switched on when boarded; a kitten getting out is stood
/// upright beside the driver's door. A parked cart in its bay is charged. Without the rovers system nothing is made and the
/// props stay. All on the main thread at the input stage (<see cref="Tick"/>), never inside a solver step.
/// </summary>
internal static class CartFleet
{
    /// <summary>Metres from the site's origin within which a controlled vehicle makes the carts.</summary>
    public const double PlaceReach = 3000;

    /// <summary>A cart within this many metres of its place counts as in its bay (charged, not "out").</summary>
    public const double BayReach = 2.5;

    /// <summary>How far a kitten may stand from a cart for "Drive" (metres, centre to centre).</summary>
    public const double DriveReach = 4;

    /// <summary>Assembly origin over the ground when set down (metres), above the tyres' reach below it.</summary>
    public const double DropClearance = 0.17;

    private static readonly HashSet<string> Placed = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Made = new(StringComparer.Ordinal);
    private static Vehicle? _lastControlled;
    private static KeyHash _driver;
    private static double _nextCharge;
    private static bool _hiddenDirty = true;
    private static SiteRenderer? _hiddenFor;
    private static bool _returnRequested;
    private static ReturnBatch? _returnBatch;
    private sealed class ReturnBatch(CelestialSystem world, KittenRosterData roster)
    {
        internal CelestialSystem World { get; } = world;
        internal KittenRosterData Roster { get; } = roster;
        internal List<ReturnMove> Moves { get; } = [];
        internal int Recreated, AlreadyParked, Busy, Failed, Age;
        internal bool Cancelled;
    }

    private sealed class ReturnMove(Vehicle vehicle, Orbit orbit, double3 bay)
    {
        internal Vehicle Vehicle { get; } = vehicle;
        internal Orbit Orbit { get; } = orbit;
        internal double3 Bay { get; } = bay;
        internal Part? Root { get; } = vehicle.Parts.Root;
        internal bool Guarded, Busy, Failed;
    }

    internal readonly record struct ReturnResult(int Moved, int Recreated, int AlreadyParked, int Busy, int Failed, int Guarded)
    {
        internal string Describe() => $"{Moved} returned, {Recreated} recreated, {AlreadyParked} already parked, {Busy} in use left in place"
            + (Failed > 0 ? $", {Failed} failed." : ".");
    }

    public static bool ReturnPending => _returnRequested || _returnBatch is { Cancelled: false };
    public static ReturnResult? LastReturn { get; private set; }
    public static string? ReturnMessage { get; private set; }
    public static bool ReturnIsError { get; private set; }

    /// <summary>What the last action did, for the window and the harness.</summary>
    public static string? Message { get; private set; }

    /// <summary>Why there are no carts as vehicles, or null.</summary>
    public static string? Problem { get; private set; }

    /// <summary>Kittens stood up beside a cart after getting out, and carts switched on when boarded (counts, for tests).</summary>
    public static int StoodUp { get; private set; }
    public static int SwitchedOn { get; private set; }
    public static int Charged { get; private set; }

    /// <summary>The data ids of the carts placed in this world (saved with the game).</summary>
    public static IReadOnlyCollection<string> PlacedIds => Placed;

    /// <summary>The vehicle id of a cart of the data.</summary>
    private const string VehiclePrefix = "Golf Cart ";
    public static string VehicleId(SceneCart cart) => VehiclePrefix + cart.Id;

    /// <summary>Update the old fleet's paint before KSA constructs the saved vehicles, retaining the saved part state.</summary>
    internal static void RestoreLegacyLiveries(UniverseData saved)
    {
        if (LaunchComplexSystem.Current?.Scene is not { } scene || saved.CelestialSystems.Count == 0) return;
        foreach (VehicleData vehicle in saved.CelestialSystems[0].Vehicles)
        {
            if (vehicle.RootPartInstance is not { } root || CartIdOf(vehicle.Id) is not { } id) continue;
            foreach (var cart in scene.Carts)
            {
                if (cart.Id != id) continue;
                string? suffix = (id, root.InstanceOf, cart.Craft) switch
                {
                    ("admin-2", "PreGame_Cart_BodyBlue", "GolfCartPink") => "Pink",
                    ("admin-0" or "science-0" or "pad-0" or "dish-0" or "crew-0" or "proving-0" or "engines-0",
                        "PreGame_Cart_Body", "GolfCartBlue") => "Blue",
                    _ => null,
                };
                if (suffix == null) break;
                string body = "PreGame_Cart_Body" + suffix;
                if (ModLibrary.Get<PartTemplate>(body).LoadFailed) break;
                string oldFrame = root.InstanceOf == "PreGame_Cart_BodyBlue" ? "PreGame_Cart_Body_FrameBlue" : "PreGame_Cart_Body_Frame";
                root.InstanceOf = body;
                if (root.SubPartInstances != null)
                    foreach (var part in root.SubPartInstances)
                        if (part.InstanceOf == oldFrame) part.InstanceOf = "PreGame_Cart_Body_Frame" + suffix;
                break;
            }
        }
    }

    /// <summary>
    /// Old carts had a second seat. Only an explicit passenger record on one of those bodies can recover crew.
    /// The native loader already restored whichever kitten owned the driver's seat.
    /// </summary>
    internal static void RestoreLegacyPassengers(UniverseData saved)
    {
        if (Universe.CurrentSystem is not { } world || saved.CelestialSystems.Count == 0) return;
        foreach (VehicleData entry in saved.CelestialSystems[0].Vehicles)
        {
            if (entry.RootPartInstance is not { InstanceOf: "PreGame_Cart_Body" or "PreGame_Cart_BodyBlue" or "PreGame_Cart_BodyPink" } root) continue;
            foreach (ModuleBase.SaveDataBase component in root.Components)
            {
                if (component is not IVASeat.SaveData { InstanceOf: "PreGame_Cart_SeatPassenger" } passenger) continue;
                if (!world.All.TryGet(entry.Id, out Vehicle? vehicle) || vehicle is not { IsDisposed: false }
                    || vehicle.Parts.Root is not { } body || body.Template.Id != root.InstanceOf) continue;
                if (Universe.KittenRoster.Find(KeyHash.Make(passenger.AssignedKittenName)) is not { } kitten
                    || kitten.AssignedVehicleId != entry.Id || Vehicle.FindCrewSeat(vehicle.Parts, kitten.NameHash) != null) continue;

                var driver = body.Modules.Get<IVASeat>();
                if (driver.Length == 1 && driver[0].TemplateId == "PreGame_Cart_SeatDriver"
                    && vehicle.AddCrew(kitten.NameHash, driver[0]) == CrewSeatResult.Seated)
                    vehicle.UpdateAfterPartTreeModification();
                else
                    kitten.LeaveVehicle(vehicle.HasLaunched);
            }
        }
    }

    public static void Install(Harmony harmony)
    {
        var menu = AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)])
            ?? throw new MissingMethodException("Part.ShowContextMenu(Vehicle, Vehicle) is gone");
        harmony.Patch(menu, postfix: new HarmonyMethod(typeof(CartFleet), nameof(AfterPartMenu)));
        var teleport = AccessTools.Method(typeof(InputEvents.TeleportInputData), nameof(InputEvents.TeleportInputData.Apply))
            ?? throw new MissingMethodException("InputEvents.TeleportInputData.Apply is gone");
        harmony.Patch(teleport, prefix: new HarmonyMethod(typeof(CartFleet), nameof(GuardReturnTeleport)));
    }

    private static int _failures;

    /// <summary>A frame of the carts threw: logged, and after three the carts stop being looked after (the game carries on).</summary>
    public static void Failed(Exception ex)
    {
        if (++_failures <= 3) Console.WriteLine("pre-game: launch-complex: carts: " + ex);
        Message = "carts: " + ex.Message;
    }

    /// <summary>A new world: nothing placed yet.</summary>
    public static void Reset()
    {
        Console.WriteLine($"pre-game: launch-complex: carts reset (placed {Placed.Count})");
        _away = false;
        Placed.Clear();
        Made.Clear();
        _lastControlled = null;
        _driver = KeyHash.Zero;
        _hiddenDirty = true;
        Message = null;
        _returnRequested = false;
        if (_returnBatch != null) _returnBatch.Cancelled = true;
        LastReturn = null;
        ComplexPanels.ClearIf(ReturnMessage);
        ReturnMessage = null;
        ReturnIsError = false;
    }

    /// <summary>From a save: these carts were placed in that world.</summary>
    public static void Restore(IEnumerable<string> placed)
    {
        Reset();
        foreach (string id in placed) Placed.Add(id);
    }

    /// <summary>The window's "Return carts to their bays" (done at the next input stage).</summary>
    public static void RequestReturn()
    {
        if (ReturnPending) return;
        _returnRequested = true;
        LastReturn = null;
        ReturnFeedback("Return requested.", false);
    }

    private static void ReturnFeedback(string message, bool error)
    {
        Message = ReturnMessage = message;
        ReturnIsError = error;
        ComplexPanels.Say(message, error);
    }

    private static void RefuseReturn(string reason)
    {
        if (!ReturnPending) return;
        _returnRequested = false;
        if (_returnBatch != null) _returnBatch.Cancelled = true;
        ReturnFeedback(reason, true);
    }

    /// <summary>The cart vehicle of a data cart, or null.</summary>
    public static Vehicle? Find(SceneCart cart, string? vehicleId = null)
    {
        var universe = Universe.CurrentSystem;
        if (universe == null) return null;
        if (universe.All.TryGet(vehicleId ?? VehicleId(cart), out Vehicle? v) && v is { IsDisposed: false } && v is not KittenEva) return v;
        // the game renames a vehicle whose id is taken (admin-0_1): such a cart is still this cart
        foreach (var item in universe.All.AsSpan())
            if (item is Vehicle { IsDisposed: false } other && other is not KittenEva && CartIdSpan(other.Id).SequenceEqual(cart.Id)) return other;
        return null;
    }

    /// <summary>The cart id of a cart vehicle's id, without the suffixes the game adds to a taken id; null for other vehicles.</summary>
    internal static string? CartIdOf(string? vehicleId)
    {
        var id = CartIdSpan(vehicleId);
        return id.IsEmpty ? null : id.ToString();
    }

    internal static ReadOnlySpan<char> CartIdSpan(string? vehicleId)
    {
        if (vehicleId == null || !vehicleId.StartsWith(VehiclePrefix, StringComparison.Ordinal)) return default;
        var id = vehicleId.AsSpan(VehiclePrefix.Length);
        while (true)
        {
            int at = id.LastIndexOf('_');
            if (at <= 0 || at == id.Length - 1) return id;
            for (int i = at + 1; i < id.Length; i++) if (!char.IsDigit(id[i])) return id;
            id = id[..at];
        }
    }

    /// <summary>Extra vehicles of one cart (a save loaded over carts already made): all but one go, never one in use.</summary>
    private static void RemoveDoubles(LaunchComplexSystem system)
    {
        var universe = Universe.CurrentSystem;
        if (universe == null || system.Scene == null) return;
        var mine = new List<Vehicle>();
        foreach (var cart in system.Scene.Carts)
        {
            mine.Clear();
            foreach (var item in universe.All.AsSpan())
                if (item is Vehicle { IsDisposed: false } v && v is not KittenEva && CartIdOf(v.Id) == cart.Id) mine.Add(v);
            if (mine.Count < 2) continue;
            Vehicle keep = mine.Find(InUse) ?? mine.Find(v => v.Id == VehicleId(cart)) ?? mine[0];
            foreach (var v in mine)
                if (!ReferenceEquals(v, keep) && !InUse(v))
                {
                    InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = v, Recovered = false });
                    DoublesRemoved++;
                }
        }
    }

    private static bool InUse(Vehicle v) => ReferenceEquals(v, Program.ControlledVehicle) || v.GetFirstOccupiedSeat() != null;

    /// <summary>Extra vehicles of a cart removed (count, for tests).</summary>
    public static int DoublesRemoved { get; private set; }

    private static int _doubleCheck;

    /// <summary>Whether a vehicle is one of the site's carts.</summary>
    public static bool IsCart(Vehicle? vehicle, LaunchComplexSystem system)
    {
        // The HUD asks for every rover each frame. Match the scene id without allocating vehicle names.
        if (vehicle == null || system.Scene?.Carts is not { } carts) return false;
        var id = CartIdSpan(vehicle.Id);
        if (id.IsEmpty) return false;
        var exact = vehicle.Id.AsSpan(VehiclePrefix.Length);
        for (int i = 0; i < carts.Count; i++)
            if (exact.SequenceEqual(carts[i].Id) || (id.Length != exact.Length && id.SequenceEqual(carts[i].Id))) return true;
        return false;
    }

    /// <summary>Where a data cart stands: site metres (ground) and yaw (radians from east, counter-clockwise).</summary>
    public static bool TryPlaceOf(LaunchComplexSystem system, SceneCart cart, out double3 at, out double yaw)
    {
        at = default;
        yaw = cart.Yaw;
        if (cart.Position is { } p)
        {
            at = new double3(p.X, p.Y, p.Z);
            return true;
        }
        if (system.Bays is not { } bays) return false;
        foreach (var bay in bays.All)
            if ($"{bay.Row}-{bay.Index}" == cart.Bay)
            {
                at = new double3(bay.Centre.X, bay.Centre.Y, 0);
                yaw = bay.Heading + Math.PI; // a parked cart faces out of its bay
                return true;
            }
        return false;
    }

    /// <summary>At the input stage of every frame.</summary>
    public static void Tick()
    {
        if (_returnBatch is { Cancelled: true }) _returnBatch = null;
        if (_failures >= 3) { RefuseReturn("The cart system is unavailable."); return; }
        if (LaunchComplexSystem.Current is not { State: SystemState.Running } system || system.Scene is not { } scene || scene.Carts.Count == 0)
        {
            RefuseReturn("No golf cart fleet is available.");
            return;
        }
        if (!ComplexOptions.Site)
        {
            RefuseReturn("The launch complex is switched off.");
            TakeAway(scene);
            return;
        }
        _away = false;
        if (Universe.CurrentSystem is not { } universe || !system.TryGetSite(out SiteFrame site))
        {
            RefuseReturn(system.SiteObstacle);
            return;
        }
        var rovers = system.Contracts.Find<IRoverService>();
        if (rovers == null)
        {
            Problem = "The golf carts need pre-game's rovers system, which is off: they stay parked as models.";
            RefuseReturn(Problem);
            return;
        }
        Problem = null;
        HoldParked(system, site);
        if (Program.IsEditorOpen) { RefuseReturn("Leave the vehicle editor before returning carts."); return; }

        Vehicle? controlled = Program.ControlledVehicle;
        WatchControl(system, site, rovers, controlled);

        // The native teleport buffer has drained before this join. Give its moves one simulation frame to update the
        // live position, then report which exact cart objects arrived.
        if (_returnBatch is { } pending && ++pending.Age >= 2) CompleteReturn(pending, site);
        if (_returnRequested)
        {
            _returnRequested = false;
            _returnBatch = ReturnAll(system, site, universe);
            if (_returnBatch.Moves.Count == 0) CompleteReturn(_returnBatch, site);
        }

        if (_settleFrames > 0) _settleFrames--;
        // never made under time compression: a vehicle made then can come apart in its first step (NaN orbit)
        else if (Universe.SimulationSpeed <= 1.5 && controlled != null && ReferenceEquals(controlled.Parent, site.Body)
            && SiteProbe.Position(controlled, site).Length() < PlaceReach)
            foreach (var cart in scene.Carts)
            {
                if (Placed.Contains(cart.Id)) continue;
                Placed.Add(cart.Id);
                _hiddenDirty = true;
                if (Find(cart) != null) continue;
                try
                {
                    Make(system, site, universe, cart);
                    Made.Add(cart.Id);
                }
                catch (Exception ex)
                {
                    Message = $"cart {cart.Id} not made: {ex.Message}";
                    Console.WriteLine("pre-game: launch-complex: " + Message);
                }
                break; // one per frame
            }

        if (_hiddenDirty || !ReferenceEquals(_hiddenFor, SiteRenderer.Current)) HideProps(system);
        Charge(system, site, universe);
        if (++_doubleCheck >= 120 && _settleFrames == 0)
        {
            _doubleCheck = 0;
            RemoveDoubles(system);
        }
    }

    private static bool _away;

    /// <summary>The complex was switched off: carts nobody uses go; they are made again when it is switched on.</summary>
    private static void TakeAway(SceneFile scene)
    {
        if (_away) return;
        _away = true;
        foreach (var cart in scene.Carts)
            if (Find(cart) is { } vehicle && !InUse(vehicle))
                InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = vehicle, Recovered = false });
        Placed.Clear();
        Made.Clear();
        _hiddenDirty = true;
    }

    /// <summary>Makes the cart's craft as a landed vehicle at its place.</summary>
    private static Vehicle Make(LaunchComplexSystem system, SiteFrame site, CelestialSystem universe, SceneCart cart)
    {
        if (!TryPlaceOf(system, cart, out double3 at, out double yaw)) throw new InvalidOperationException($"no bay \"{cart.Bay}\" in layout.json");
        string folder = CraftFolder(cart.Craft) ?? throw new InvalidOperationException($"no saved craft \"{cart.Craft}\" in any mod's Vehicles folder");
        var save = UncompressedVehicleSave.FromDirectory(folder) ?? throw new InvalidOperationException($"\"{cart.Craft}\" is not a saved craft");
        PartTree tree = save.Load(Program.MainViewport) ?? throw new InvalidOperationException($"\"{cart.Craft}\" did not load (missing parts?)");
        if (tree.Root == null) throw new InvalidOperationException($"\"{cart.Craft}\" has no parts");
        tree.ApplyTankAssignments();
        OffsetMassProperties mass = tree.ComputeInertMassPropertiesAsmb() + tree.ComputePropellantMassPropertiesAsmb();
        double3 com = double3.Unpack(in mass.Offset);
        double ground = Math.Max(at.Z, site.TerrainHeight(at.X, at.Y) - site.OriginHeight);
        Pose(site, new double3(at.X, at.Y, ground + DropClearance), yaw, com, new byte4(240, 240, 240, 255),
            out Orbit orbit, out doubleQuat body2Cce, out double3 rates);
        var vehicle = Vehicle.CreateVehicle(universe, body2Cce, rates, site.Body, VehicleId(cart), tree.Root, orbit);
        site.Body.Children.Add(vehicle);
        vehicle.UpdatePerFrameData();
        Message = $"{vehicle.Id} parked at {(cart.Bay ?? "its place")}";
        Console.WriteLine($"pre-game: launch-complex: made {vehicle.Id} (placed {Placed.Count})");
        return vehicle;
    }

    /// <summary>The craft's folder: Vehicles/&lt;craft&gt; of the enabled mods, in load order.</summary>
    private static string? CraftFolder(string craft)
    {
        foreach (var (_, folder) in ModFolders.Enabled())
        {
            string dir = Path.Combine(folder, "Vehicles", craft);
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    /// <summary>
    /// A rover-like craft (part axes +X up, +Y right, +Z forward) standing at a site point facing
    /// yaw: its orbit at the centre of mass, its body turn and the ground's spin.
    /// </summary>
    private static void Pose(SiteFrame site, double3 at, double yaw, double3 comAsmb, byte4 colour,
        out Orbit orbit, out doubleQuat body2Cce, out double3 bodyRates)
    {
        var body = site.Body;
        UniverseTime time = Universe.GetNextSimStep().NextTime;
        double3 up = site.UpCcf;
        double3 forward = site.DirectionToCcf(new double3(Math.Cos(yaw), Math.Sin(yaw), 0));
        double3 right = double3.Cross(forward, up);
        double3 centreCcf = site.ToCcf(at) + up * comAsmb.X + right * comAsmb.Y + forward * comAsmb.Z;
        doubleQuat ccf2Cce = body.GetCcf2Cce(time);
        // The game's body frame: +X the nose (here up), +Z down (here forward), so "up" for ComputeBody2Cce is -forward.
        body2Cce = Vehicle.ComputeBody2Cce(up.Transform(ccf2Cce), (-forward).Transform(ccf2Cce));
        doubleQuat ccf2Cci = body.GetCcf2Cci(time);
        double3 positionCci = centreCcf.Transform(ccf2Cci);
        double3 spinCci = ((IParentBody)body).GetAngularVelocityCci();
        bodyRates = spinCci.Transform(body.GetCci2Cce()).Transform(body2Cce.Inverse());
        orbit = Orbit.CreateFromStateCci(body, time, positionCci, double3.Cross(spinCci, positionCci), colour);
    }

    /// <summary>For tests: a cart set down at a site point facing yaw (radians), still.</summary>
    public static void MoveTo(SiteFrame site, Vehicle vehicle, double3 at, double yaw)
    {
        double ground = Math.Max(at.Z, site.TerrainHeight(at.X, at.Y) - site.OriginHeight);
        Pose(site, new double3(at.X, at.Y, ground + DropClearance), yaw, vehicle.CenterOfMassAsmb, vehicle.Orbit.OrbitLineColor,
            out Orbit orbit, out doubleQuat body2Cce, out double3 rates);
        InputEvents.TeleportInputBuffer.Add(new InputEvents.TeleportInputData { Vehicle = vehicle, Orbit = orbit, Body2Cce = body2Cce, BodyRates = rates });
    }

    /// <summary>For tests: every cart vehicle removed and nothing placed, as in a world that never had carts.</summary>
    public static int RemoveAll(LaunchComplexSystem system)
    {
        int n = 0;
        foreach (var cart in system.Scene?.Carts ?? [])
            if (Find(cart) is { } v)
            {
                InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = v, Recovered = false });
                n++;
            }
        Reset();
        _settleFrames = 10; // the game destroys them a frame or two later: place nothing until they are gone
        return n;
    }

    private static int _settleFrames;

    /// <summary>Every unoccupied, uncontrolled cart back to its place, and a missing one made again.</summary>
    private static ReturnBatch ReturnAll(LaunchComplexSystem system, SiteFrame site, CelestialSystem universe)
    {
        var batch = new ReturnBatch(universe, Universe.KittenRoster);
        foreach (var cart in system.Scene!.Carts)
        {
            try
            {
                if (!TryPlaceOf(system, cart, out double3 at, out double yaw)) throw new InvalidOperationException("No parking place.");
                var vehicle = Find(cart);
                if (vehicle == null)
                {
                    Make(system, site, universe, cart);
                    batch.Recreated++;
                    Placed.Add(cart.Id);
                    continue;
                }
                if (InUse(vehicle)) { batch.Busy++; continue; }
                double ground = Math.Max(at.Z, site.TerrainHeight(at.X, at.Y) - site.OriginHeight);
                var centre = ParkingCentre(vehicle, at, ground, yaw);
                if (AlreadyParked(vehicle, site, centre, yaw)) { batch.AlreadyParked++; continue; }
                Pose(site, new double3(at.X, at.Y, ground + DropClearance), yaw, vehicle.CenterOfMassAsmb, vehicle.Orbit.OrbitLineColor,
                    out Orbit orbit, out doubleQuat body2Cce, out double3 rates);
                batch.Moves.Add(new ReturnMove(vehicle, orbit, centre));
                InputEvents.TeleportInputBuffer.Add(new InputEvents.TeleportInputData { Vehicle = vehicle, Orbit = orbit, Body2Cce = body2Cce, BodyRates = rates });
            }
            catch (Exception ex)
            {
                batch.Failed++;
                Console.WriteLine($"pre-game: launch-complex: cart {cart.Id} not returned: {ex.Message}");
            }
        }
        _hiddenDirty = true;
        return batch;
    }

    private static double3 ParkingCentre(Vehicle vehicle, double3 at, double ground, double yaw)
    {
        var com = vehicle.CenterOfMassAsmb;
        var forward = new double3(Math.Cos(yaw), Math.Sin(yaw), 0);
        var right = new double3(forward.Y, -forward.X, 0);
        return new double3(at.X, at.Y, ground + DropClearance + com.X) + right * com.Y + forward * com.Z;
    }

    private static bool AlreadyParked(Vehicle vehicle, SiteFrame site, double3 centre, double yaw)
    {
        if (!ReferenceEquals(vehicle.Parent, site.Body) || !vehicle.Situation.HasAnyContact()
            || (SiteProbe.Position(vehicle, site) - centre).Length() > .3
            || SiteProbe.GroundVelocity(vehicle, site).Length() > .3) return false;
        const double uprightAndAligned = .9961946980917455; // cos(5 degrees)
        if (SiteProbe.AxesUp(vehicle, site).X < uprightAndAligned) return false;
        var body2Ccf = vehicle.GetBody2Cci().Concatenate(site.Body.GetCci2Ccf());
        var forward = site.DirectionFromCcf(double3.UnitZ.Transform(body2Ccf));
        return forward.X * Math.Cos(yaw) + forward.Y * Math.Sin(yaw) >= uprightAndAligned;
    }

    private static bool SameWorld(ReturnBatch batch) => ReferenceEquals(batch.World, Universe.CurrentSystem)
        && ReferenceEquals(batch.Roster, Universe.KittenRoster);

    private static bool LiveReturnMove(ReturnBatch batch, ReturnMove move)
    {
        if (!SameWorld(batch) || move.Vehicle is not { IsDisposed: false, Parts.IsDisposed: false } vehicle
            || !ReferenceEquals(vehicle.Parts.Root, move.Root)) return false;
        var all = batch.World.All.AsSpan();
        return (uint)vehicle.LookupIndex < (uint)all.Length && ReferenceEquals(all[vehicle.LookupIndex], vehicle);
    }

    /// <summary>Normal native input ordering is preserved. Only our exact orbit and vehicle pair can be refused here.</summary>
    private static bool GuardReturnTeleport(ref InputEvents.TeleportInputData __instance)
    {
        if (_returnBatch is not { } batch) return true;
        foreach (var move in batch.Moves)
        {
            if (!ReferenceEquals(move.Vehicle, __instance.Vehicle) || !ReferenceEquals(move.Orbit, __instance.Orbit)) continue;
            move.Guarded = true;
            if (batch.Cancelled || !ComplexOptions.Site || Program.IsEditorOpen || !LiveReturnMove(batch, move))
            {
                move.Failed = true;
                return false;
            }
            if (InUse(move.Vehicle)) { move.Busy = true; return false; }
            return true;
        }
        return true;
    }

    private static void CompleteReturn(ReturnBatch batch, SiteFrame site)
    {
        _returnBatch = null;
        int moved = 0, guarded = 0;
        foreach (var move in batch.Moves)
        {
            if (move.Guarded) guarded++;
            if (move.Busy) { batch.Busy++; continue; }
            if (move.Failed || !LiveReturnMove(batch, move) || !ReferenceEquals(move.Vehicle.Parent, site.Body)
                || (SiteProbe.Position(move.Vehicle, site) - move.Bay).Length() > .5)
            {
                batch.Failed++;
                continue;
            }
            moved++;
        }
        var returned = new ReturnResult(moved, batch.Recreated, batch.AlreadyParked, batch.Busy, batch.Failed, guarded);
        LastReturn = returned;
        ReturnFeedback(returned.Describe(), returned.Failed > 0);
    }

    /// <summary>Boarded: the cart is switched on. Got out: the kitten stands beside the driver's door.</summary>
    private static void WatchControl(LaunchComplexSystem system, SiteFrame site, IRoverService rovers, Vehicle? controlled)
    {
        if (ReferenceEquals(controlled, _lastControlled)) return;
        var before = _lastControlled;
        var previousDriver = _driver;
        _lastControlled = controlled;
        _driver = KeyHash.Zero;
        if (controlled is { IsDisposed: false } && IsCart(controlled, system))
        {
            _driver = controlled.GetFirstOccupiedSeat()?.AssignedKittenHash ?? KeyHash.Zero;
            if (rovers.TrySetPower(controlled.Id, RoverPower.On)) SwitchedOn++;
        }
        // Switching from the cart to a different kitten nearby is not the driver getting out.
        if (controlled is KittenEva { IsDisposed: false } kitten && before is { IsDisposed: false } cart
            && previousDriver != KeyHash.Zero && kitten.Hash == previousDriver
            && (SiteProbe.Position(kitten, site) - SiteProbe.Position(cart, site)).Length() < 6)
        {
            StandBeside(site, kitten, cart);
            StoodUp++;
        }
    }

    /// <summary>Upright on the ground 1.1 m to the left of the cart's middle (the driver's side), facing the way the cart faces.</summary>
    private static void StandBeside(SiteFrame site, KittenEva kitten, Vehicle cart)
    {
        var body2Ccf = cart.GetBody2Cci().Concatenate(site.Body.GetCci2Ccf());
        double3 forward = site.DirectionFromCcf(double3.UnitZ.Transform(body2Ccf));
        double3 right = site.DirectionFromCcf(double3.UnitY.Transform(body2Ccf));
        forward = new double3(forward.X, forward.Y, 0).NormalizeOrZero();
        right = new double3(right.X, right.Y, 0).NormalizeOrZero();
        double3 centre = SiteProbe.Position(cart, site);
        double floor = centre.Z - cart.CenterOfMassAsmb.X; // the assembly datum under the cart's middle
        double3 at = centre - right * 1.1;
        var place = new ScenePlace("cart-door", "beside the cart", new System.Numerics.Vector3((float)at.X, (float)at.Y, (float)floor),
            (float)Math.Atan2(forward.Y, forward.X));
        KittenVisits.Place(kitten, site, place);
    }

    /// <summary>A parked cart standing in its bay is charged full, every few seconds.</summary>
    /// <summary>
    /// Under time compression a cart nobody uses and that stands still goes on rails at once, as the rovers' parking does
    /// after a still second: at 3000x a cart left to its physics would be thrown over.
    /// </summary>
    private static void HoldParked(LaunchComplexSystem system, SiteFrame site)
    {
        if (Universe.SimulationSpeed <= 1.5) return;
        foreach (var cart in system.Scene!.Carts)
        {
            if (Find(cart) is not { } vehicle || InUse(vehicle) || vehicle.Situation.IsOnRails()) continue;
            if (SiteProbe.GroundVelocity(vehicle, site).Length() > 0.3) continue;
            var states = vehicle.GetPhysicsStatesMutable();
            states.Props.Situation = states.Props.Situation.WithOnRails(isOnRails: true);
            Held++;
        }
    }

    /// <summary>Carts put on rails under time compression (count, for tests).</summary>
    public static int Held { get; private set; }

    private static void Charge(LaunchComplexSystem system, SiteFrame site, CelestialSystem universe)
    {
        double now = Universe.GetElapsedSeconds();
        if (now < _nextCharge && now > _nextCharge - 10) return;
        _nextCharge = now + 2;
        foreach (var cart in system.Scene!.Carts)
        {
            if (Find(cart) is not { } vehicle || ReferenceEquals(vehicle, Program.ControlledVehicle)) continue;
            if (!TryPlaceOf(system, cart, out double3 at, out _)) continue;
            double3 p = SiteProbe.Position(vehicle, site);
            if (Math.Sqrt((p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y)) > BayReach) continue;
            if (SiteProbe.GroundVelocity(vehicle, site).Length() > 0.3) continue;
            var batteries = vehicle.Parts.Batteries;
            ReadOnlySpan<Battery> modules = batteries.Modules;
            ReadOnlySpan<BatteryState> states = batteries.States;
            bool full = true;
            for (int i = 0; i < modules.Length && i < states.Length; i++)
                if (states[i].Charge.Value() < modules[i].MaximumCapacity.Value() * 0.999) full = false;
            if (full) continue;
            foreach (Battery module in modules)
            {
                var r = batteries.GetModuleAndAllMutableStatesForInitialization(module);
                r.Module.Refill(ref r.State);
            }
            Charged++;
        }
    }

    /// <summary>Charge of a cart (0 to 1), or NaN.</summary>
    public static double ChargeOf(Vehicle vehicle)
    {
        var batteries = vehicle.Parts.Batteries;
        ReadOnlySpan<Battery> modules = batteries.Modules;
        ReadOnlySpan<BatteryState> states = batteries.States;
        double charge = 0, capacity = 0;
        for (int i = 0; i < modules.Length && i < states.Length; i++)
        {
            charge += states[i].Charge.Value();
            capacity += modules[i].MaximumCapacity.Value();
        }
        return capacity > 0 ? charge / capacity : double.NaN;
    }

    /// <summary>The props each placed cart stands in for are not drawn at its place.</summary>
    private static void HideProps(LaunchComplexSystem system)
    {
        _hiddenFor = SiteRenderer.Current;
        _hiddenDirty = false;
        if (_hiddenFor == null) return;
        _hiddenFor.ShowAllProps();
        foreach (var cart in system.Scene!.Carts)
            if (Placed.Contains(cart.Id) && cart.Replaces.Count > 0 && TryPlaceOf(system, cart, out double3 at, out _))
                _hiddenFor.HideProps(cart.Replaces, at.X, at.Y);
    }

    /// <summary>"Drive" in the game's right click menu of a rover with a free seat, for a kitten standing near it.</summary>
    private static void AfterPartMenu(Vehicle? vehicle, Vehicle? controlledVehicle, ref bool __result)
    {
        try
        {
            if (__result || vehicle == null || controlledVehicle is not KittenEva kitten || vehicle is KittenEva) return;
            if (LaunchComplexSystem.Current is not { } system || system.Contracts.Find<IRoverService>() is not { } rovers) return;
            if (vehicle.Id is not { } id || !rovers.IsRover(id)) return;
            if ((vehicle.GetPositionCci() - kitten.GetPositionCci()).Length() > DriveReach) return;
            if (DoorFor(vehicle, kitten) is not { } door) return;
            if (ImGui.MenuItem("Drive"))
            {
                Board(kitten, vehicle, door);
                __result = true;
            }
        }
        catch (Exception ex)
        {
            Message = "Drive: " + ex.Message;
        }
    }

    /// <summary>A reachable door to a free seat, using the game's boarding check on both sides.</summary>
    public static EVADoor? DoorFor(Vehicle vehicle, KittenEva kitten)
    {
        vehicle.Parts.EnsureDerived(DerivedData.EvaSeats);
        foreach (EVADoor door in vehicle.Parts.EVADoors.Modules)
            if (door.AlignedSeat != null && kitten.CheckBoarding(vehicle, door) == BoardingCheck.Ready) return door;
        return null;
    }

    /// <summary>The kitten gets in, as the game's own "Enter" does (at the next input stage).</summary>
    public static void Board(KittenEva kitten, Vehicle vehicle, EVADoor door) =>
        InputEvents.KittenBoardBuffer.Add(new InputEvents.KittenBoardData { Kitten = kitten, Host = vehicle, Door = door });

    /// <summary>The kitten in the driver's seat gets out, as the game's "EVA" button does.</summary>
    public static string Leave(Vehicle vehicle)
    {
        var seat = vehicle.GetFirstOccupiedSeat() ?? throw new InvalidOperationException("nobody sits in " + vehicle.Id);
        return EVADoor.PerformEvaForSeat(vehicle, seat).ToString();
    }
}
