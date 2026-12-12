using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.TheDish.Core;

namespace MeowSci.TheDish.Game;

/// <summary>
/// Finds every Dish part in the world and turns it, once a frame between physics steps (<see cref="FrameHook"/>).
/// The motors run on simulation time, so a dish is where it should be at any time warp and after any absence. The
/// steady state allocates nothing. Main thread only.
/// </summary>
internal sealed class DishController
{
    /// <summary>Dishes further from the camera than this are not turned; they catch up when they come near.</summary>
    private const double PoseDistance = 100_000.0;

    /// <summary>A station nearer than this is the pad under the dish: nothing to point at.</summary>
    private const double PadDistance = 2_000.0;

    /// <summary>m/s2 of thrust that counts as flying under power.</summary>
    private const double PoweredAcceleration = 1.0;

    /// <summary>Frames between looks for a craft to point at, and between sweeps for parts that are gone.</summary>
    private const int RelaySearchFrames = 20;
    private const int SweepFrames = 600;

    /// <summary>Frames after a load in which a dish may take its first pose at once.</summary>
    private const int SnapFrames = 300;

    private readonly Dictionary<Part, Dish> _byPart = new(ReferenceEqualityComparer.Instance);
    private readonly List<Dish> _dishes = new();
    private readonly List<Dish> _gone = new();
    private readonly CommsHop[] _hops = new CommsHop[8];
    private DishSaveFile? _restore;
    private bool _wasInEditor;
    private long _frame;

    /// <summary>24 and 10 degrees a minute instead of the quick default, for every dish.</summary>
    public bool RealParkesSpeed;

    public DriveSpeeds Speeds => RealParkesSpeed ? DriveSpeeds.RealParkes : DriveSpeeds.Fun;

    /// <summary>Every dish in the world, in the order the game lists its vessels.</summary>
    public IReadOnlyList<Dish> Dishes => _dishes;

    public long Frames => _frame;

    /// <summary>One frame: find the dishes, choose what each looks at, run the motors, pose what is in sight.</summary>
    public void Update(double dtPlayer)
    {
        using var zone = DishProfiler.Cpu(CpuRow.Update);
        _frame++;
        if (Program.Editor is { } editor)
        {
            StowForEditor(editor);
            return;
        }
        _wasInEditor = false;
        if (Universe.CurrentSystem is not { } system) return;

        double now = Universe.GetElapsedTime().Seconds();
        double3 camera = Program.GetMainCamera().PositionEcl;
        _dishes.Clear();
        ReadOnlySpan<Astronomical> all = system.All.AsSpan();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is not Vehicle { IsDisposed: false } vehicle) continue;
            // Every Dish is an antenna, so the vessel's own antenna list finds them without walking its parts.
            Span<Antenna> antennas = vehicle.Parts.Modules.Get<Antenna>();
            int index = 0;
            for (int j = 0; j < antennas.Length; j++)
            {
                Part part = antennas[j].Parent;
                if (part.Template.Id != Dish.PartId) continue;
                if (!_byPart.TryGetValue(part, out Dish? dish))
                {
                    dish = new Dish(part);
                    _byPart.Add(part, dish);
                }
                if (!dish.Bind()) continue;
                dish.Seen = _frame;
                dish.Vehicle = vehicle;
                dish.Index = index++;
                _dishes.Add(dish);
            }
        }
        if (_restore != null) Restore();

        for (int i = 0; i < _dishes.Count; i++)
        {
            Dish dish = _dishes[i];
            double seconds = double.IsNaN(dish.UpdatedAt) ? 0.0 : now - dish.UpdatedAt;
            dish.UpdatedAt = now;
            Turn(dish, system, seconds);
            if (double3.Distance(dish.Vehicle.GetPositionEcl(), camera) < PoseDistance && dish.ApplyPose(dtPlayer))
                WakeNeighbours(dish, system);
        }
        if (_frame % SweepFrames == 0) Sweep();
    }

    /// <summary>
    /// The game parks a craft at rest ("on rails") and wakes it only for its own moving parts: one lying in the bowl
    /// would hang in the air when the dish tips. Nothing in reach, nothing woken: a dish alone stays parked.
    /// </summary>
    private static void WakeNeighbours(Dish dish, CelestialSystem system)
    {
        Vehicle vehicle = dish.Vehicle;
        double3 at = vehicle.GetPositionEcl();
        ReadOnlySpan<Astronomical> all = system.All.AsSpan();
        bool any = false;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is not Vehicle { IsDisposed: false } other || ReferenceEquals(other, vehicle)) continue;
            if (double3.Distance(other.GetPositionEcl(), at) > vehicle.BoundingSphereRadiusBody + other.BoundingSphereRadiusBody) continue;
            other.TakeOffRails();
            any = true;
        }
        if (any) vehicle.TakeOffRails();
    }

    private void Turn(Dish dish, CelestialSystem system, double seconds)
    {
        Vehicle vehicle = dish.Vehicle;
        double pressure = vehicle.ComputeDynamicPressure();
        double radius = vehicle.Parent.GetPhysicalAtmosphere() == null ? 0.0 : vehicle.Parent.GetAtmosphereRadius();
        bool inAir = vehicle.GetPositionCce().LengthSquared() < radius * radius;
        // "Active" is only armed (an engine outside the staging always is); thrusters alone do not count as flying.
        bool underPower = inAir && vehicle.IsAnyEngineActive()
            && vehicle.ComputeLiveThrust() > PoweredAcceleration * vehicle.TotalMass;
        bool flying = dish.Stow.Update(pressure, underPower, inAir,
            vehicle.Situation.HasTerrainContact(), Math.Max(0.0, seconds));
        ChooseTarget(dish, system);

        DishAngles wanted;
        if (flying || dish.Mode == DishMode.Stow)
            wanted = dish.Drive.Angles with { Zenith = 0.0 };
        else if (dish.Mode == DishMode.Manual)
            wanted = dish.Manual;
        else if (dish.Target != DishTarget.None)
            wanted = dish.TargetAngles;
        else
            wanted = dish.Drive.Angles; // no signal to follow: wait where it is

        bool settled = dish.Mode != DishMode.Track || dish.Target != DishTarget.None;
        if (seconds < 0.0 || (_frame < dish.SnapUntilFrame && settled))
        {
            dish.SnapUntilFrame = 0;
            dish.Drive.SnapTo(wanted);
        }
        else
        {
            dish.Drive.Advance(wanted, seconds, Speeds);
        }
    }

    /// <summary>
    /// What a tracking dish looks at: the next hop home when the mount can reach it, else the craft it relays for that
    /// stands highest, else as near to the hop home as the mount goes. The pad it stands on is no target.
    /// </summary>
    private void ChooseTarget(Dish dish, CelestialSystem system)
    {
        Vehicle vehicle = dish.Vehicle;
        dish.Target = DishTarget.None;
        dish.TargetName = null;
        if (vehicle.Signal.Status == SignalStatus.Connected && CommsNetwork.PathHome(vehicle, _hops) > 0)
        {
            ref readonly CommsHop hop = ref _hops[0];
            if (hop.Distance > PadDistance && Aim(dish, hop.ToEcl - hop.FromEcl, out DishAngles angles))
            {
                dish.Target = DishTarget.Home;
                dish.TargetAngles = angles;
                dish.TargetName = hop.ToVehicle?.Id ?? hop.ToStation?.Key;
            }
        }
        if (dish.Target != DishTarget.None && DishPointing.WithinLimit(dish.TargetAngles))
        {
            dish.RelayedCraft = null;
            return;
        }
        if ((_frame + dish.Index) % RelaySearchFrames == 0) dish.RelayedCraft = HighestRelayed(dish, system);
        if (dish.RelayedCraft is { IsDisposed: false } craft && ReferenceEquals(craft.Signal.Via, vehicle)
            && Aim(dish, craft.GetPositionEcl() - vehicle.GetPositionEcl(), out DishAngles relayed)
            && DishPointing.WithinLimit(relayed))
        {
            dish.Target = DishTarget.Relayed;
            dish.TargetAngles = relayed;
            dish.TargetName = craft.Id;
        }
    }

    private static Vehicle? HighestRelayed(Dish dish, CelestialSystem system)
    {
        Vehicle vehicle = dish.Vehicle;
        Vehicle? best = null;
        double bestZenith = DishPointing.MaxZenith;
        ReadOnlySpan<Astronomical> all = system.All.AsSpan();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is not Vehicle { IsDisposed: false } craft || !ReferenceEquals(craft.Signal.Via, vehicle)
                || craft.Signal.Status != SignalStatus.Connected) continue;
            if (!Aim(dish, craft.GetPositionEcl() - vehicle.GetPositionEcl(), out DishAngles angles)
                || angles.Zenith > bestZenith) continue;
            best = craft;
            bestZenith = angles.Zenith;
        }
        return best;
    }

    /// <summary>The angles that point <paramref name="dish"/> along an ecliptic-frame direction.</summary>
    private static bool Aim(Dish dish, double3 directionEcl, out DishAngles angles)
    {
        // The vessel's body axes are its assembly axes, and the Cce frame is parallel to the ecliptic one.
        double3 inVessel = directionEcl.Transform(doubleQuat.Inverse(dish.Vehicle.Body2Cce));
        double3 inPart = inVessel.Transform(doubleQuat.Inverse(dish.Part.Asmb2VehicleAsmb));
        return DishPointing.TryFromDirection(inPart.X, inPart.Y, inPart.Z, dish.Drive.Azimuth, out angles);
    }

    /// <summary>The editor works on the template pose: dishes on a vessel it opens go to the zenith at once.</summary>
    private void StowForEditor(VehicleEditor editor)
    {
        if (!_wasInEditor)
        {
            foreach (Dish dish in _byPart.Values)
            {
                dish.Drive.SnapTo(default);
                if (dish.Bind()) dish.ResetPose();
            }
            _dishes.Clear();
        }
        _wasInEditor = true;
    }

    private void Sweep()
    {
        foreach (Dish dish in _byPart.Values)
            if (dish.Seen != _frame) _gone.Add(dish);
        for (int i = 0; i < _gone.Count; i++) _byPart.Remove(_gone[i].Part);
        _gone.Clear();
    }

    // ------------------------------------------------------------------ player actions

    /// <summary>The dish of a part in the world as of the last frame; null in the editor and for every other part.</summary>
    public Dish? Find(Part part)
        => _byPart.TryGetValue(part, out Dish? dish) && dish.Seen == _frame ? dish : null;

    public void SetMode(Dish dish, DishMode mode)
    {
        // Manual starts from where the dish is, so choosing it moves nothing.
        if (mode == DishMode.Manual && dish.Mode != DishMode.Manual) dish.Manual = dish.Drive.Angles;
        dish.Mode = mode;
    }

    /// <summary>Manual, at these angles (clamped to the mount).</summary>
    public void PointAt(Dish dish, DishAngles angles)
    {
        dish.Mode = DishMode.Manual;
        dish.Manual = DishPointing.Clamp(angles);
    }

    // ------------------------------------------------------------------ game saves

    public void OnGameSaved(string folder)
    {
        var file = new DishSaveFile { RealParkesSpeed = RealParkesSpeed };
        foreach (Dish dish in _dishes)
        {
            file.Dishes.Add(new SavedDish
            {
                Vehicle = dish.Vehicle.Id,
                Index = dish.Index,
                Mode = dish.Mode.ToString(),
                AzimuthDegrees = Math.Round(dish.Manual.Azimuth / DishPointing.DegreesToRadians, 4),
                ZenithDegrees = Math.Round(dish.Manual.Zenith / DishPointing.DegreesToRadians, 4),
            });
        }
        file.Write(folder);
    }

    public void OnWorldReplaced()
    {
        _byPart.Clear();
        _dishes.Clear();
        _restore = null;
    }

    public void OnGameLoaded(string folder)
    {
        _byPart.Clear();
        _dishes.Clear();
        // No file (a save from before the mod): every dish tracks, and still takes its first pose at once.
        _restore = DishSaveFile.Read(folder) ?? new DishSaveFile();
        RealParkesSpeed = _restore.RealParkesSpeed;
    }

    /// <summary>Gives the loaded vessels' dishes their saved modes on the first frame after the load.</summary>
    private void Restore()
    {
        foreach (Dish dish in _dishes)
        {
            dish.SnapUntilFrame = _frame + SnapFrames;
            SavedDish? saved = _restore!.Dishes.Find(d => d.Vehicle == dish.Vehicle.Id && d.Index == dish.Index);
            if (saved == null) continue;
            dish.Manual = DishPointing.Clamp(new DishAngles(saved.AzimuthDegrees * DishPointing.DegreesToRadians,
                saved.ZenithDegrees * DishPointing.DegreesToRadians));
            dish.Mode = DishSaveFile.ModeOf(saved);
        }
        _restore = null;
    }
}
