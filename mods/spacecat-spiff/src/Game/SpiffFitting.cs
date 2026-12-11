using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// Fits the default Spacecat Spiff arrangement (<see cref="SpiffLayout.DefaultArrangement"/>) to a configured
/// kitten's own part tree, the way the vehicle editor attaches a part by its stack connector, and takes it off again.
/// Runs on the main thread between physics steps (<see cref="SpiffFrameHook"/>), in flight or before the editor opens.
/// </summary>
internal static class SpiffFitting
{
    /// <summary>Mass the default parts add, kilograms (tank shell and full tank, two engines at scale 1):
    /// used to size the engines before they exist (docs/parts-and-tuning.md).</summary>
    public const double FittedMassKg = 52.0;

    /// <summary>The foot-rocket scale chosen at the last fitting, for the window and the harness.</summary>
    public static double LastEngineScale { get; private set; } = 1.0;

    /// <summary>A scale to use instead of the computed one (harness tuning: <c>spiff.tune</c>), or null.</summary>
    public static double? EngineScaleOverride { get; set; }

    public static bool IsSpiffPart(Part? part) =>
        part?.FullPart.Template.Id is SpiffLayout.TankPartId or SpiffLayout.EnginePartId;

    /// <summary>Whether every node of the default arrangement carries a part.</summary>
    public static bool IsFitted(KittenEva kitten)
    {
        var root = kitten.Parts.Root;
        return SpiffLayout.DefaultArrangement.All(slot => SpiffConnectors.Find(root, slot.Anchor)?.Connection != null);
    }

    /// <summary>The engine scale for this kitten where it is now: full-throttle TWR of
    /// <see cref="SpiffLayout.TargetMaxTwr"/> on its parent body's surface.</summary>
    public static double EngineScaleFor(KittenEva kitten, out double gravity, out bool atmosphere)
    {
        IParentBody body = kitten.Parent;
        gravity = body.Mu / (body.MeanRadius * body.MeanRadius);
        atmosphere = body.GetPhysicalAtmosphere() != null;
        if (EngineScaleOverride is { } forced) return Math.Clamp(forced, 0.05, 2.0);
        return SpiffLayout.EngineScaleFor(gravity, kitten.TotalMass + FittedMassKg, atmosphere);
    }

    /// <summary>Puts the default parts on every free default node. Returns how many parts it fitted.</summary>
    public static int Fit(KittenEva kitten)
    {
        var tree = kitten.Parts;
        var root = tree.Root;
        SpiffConnectors.EnsureDefaults(root);
        tree.RecomputeAllDerivedData();
        double engineScale = EngineScaleFor(kitten, out _, out _);
        int fitted = 0;
        var built = new List<Part>();
        try
        {
            foreach (var (anchorName, partId) in SpiffLayout.DefaultArrangement)
            {
                var anchor = SpiffConnectors.Find(root, anchorName)
                    ?? throw new InvalidOperationException($"The kitten has no {anchorName} node.");
                if (anchor.Connection != null) continue; // the player's own part stays
                bool engine = partId == SpiffLayout.EnginePartId;
                built.Add(Attach(root, anchor, partId, engine ? SpiffLayout.EngineConnector : SpiffLayout.TankConnector,
                    engine ? engineScale : 1.0));
                fitted++;
            }
        }
        catch
        {
            foreach (var part in built) Detach(part);
            tree.RecomputeAllDerivedData();
            throw;
        }
        if (fitted == 0) return 0;
        LastEngineScale = engineScale;
        // A new part builds its sub-parts' vehicle-frame matrices in its own one-part tree; moving it onto the
        // kitten does not clear those caches, so without this the foot bells (and their nozzles) stay at the
        // kitten's origin pointing forward (measured in game: thrust axis +X at (-0.05, 0, 0)).
        tree.ResetCachedPosMatrixValues();
        tree.RecomputeAllDerivedData();
        kitten.UpdateVehicleConfiguration();
        FillTanks(kitten);
        return fitted;
    }

    /// <summary>Takes every part on a Spacecat Spiff node off the kitten (and whatever hangs from it).</summary>
    public static int Strip(KittenEva kitten)
    {
        var root = kitten.Parts.Root;
        var children = new List<Part>();
        foreach (var anchor in SpiffConnectors.GetOwned(root))
        {
            if (anchor.Connection?.OtherPart(root) is { } child && ReferenceEquals(child.TreeParent, root) && !children.Contains(child))
                children.Add(child);
        }
        foreach (var child in children) Detach(child);
        if (children.Count > 0)
        {
            kitten.Parts.RecomputeAllDerivedData();
            kitten.UpdateVehicleConfiguration();
        }
        return children.Count;
    }

    private static Part Attach(Part root, Part.Connector anchor, string partId, string connectorName, double scale)
    {
        PartTemplate template;
        // ModLibrary.TryGet has no case for part templates in this KSA build; Get throws for an unknown id.
        try { template = ModLibrary.Get<PartTemplate>(partId); }
        catch (Exception ex) { throw new InvalidOperationException($"The {partId} part did not load (see the game log).", ex); }

        var part = new Part(template.Id, template);
        part.CreateOwnTree().ReinitializeDerivedValues();
        if (Math.Abs(scale - 1.0) > 1e-9)
        {
            part.Scale = new double3(scale);
            part.RefreshScale();
        }
        var mate = part.Connectors.FirstOrDefault(c => c.Id == connectorName)
            ?? throw new InvalidOperationException($"{partId} has no {connectorName} connector.");

        // The editor's stack seat (EditorSnapMath.SeatStack with no user twist): the anchor's frame turned half a
        // turn about its own Z faces the part's connector, and the two positions coincide.
        doubleQuat anchorRotation = anchor.Asmb2VehicleAsmb;
        doubleQuat mated = doubleQuat.CreateFromAxisAngle(new double3(0, 0, 1).Transform(anchorRotation), Math.PI) * anchorRotation;
        doubleQuat rotation = (mated * doubleQuat.Inverse(mate.Asmb2ParentAsmb)).NormalizeOrIdentity();
        double3 position = anchor.PositionVehicleAsmb - mate.PositionParentAsmb.Transform(rotation);
        part.Asmb2ParentAsmb = rotation;
        part.PositionParentAsmb = position;
        part.Asmb2ParentAsmbSafe = rotation;
        part.PositionParentAsmbSafe = position;
        part.SetStage(root.Stage);

        Part.Connection.Connect(anchor, mate);
        if (!root.AddChild(part))
        {
            anchor.Connection?.Disconnect();
            throw new InvalidOperationException($"The kitten refused the {partId} part.");
        }
        return part;
    }

    private static void Detach(Part part)
    {
        if (part.TreeParent != null && !part.Disconnect())
            throw new InvalidOperationException($"Could not take {part.Id} off the kitten.");
        try { part.Tree?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: releasing {part.Id}: {ex.Message}"); }
    }

    /// <summary>Fills the Spacecat Spiff tanks only (the kitten's own pack, air and water are left alone).</summary>
    private static void FillTanks(KittenEva kitten)
    {
        var tree = kitten.Parts;
        try
        {
            tree.ApplyTankAssignments();
            if (!ModuleStateful<Mole, MoleState, MoleGlobalState, EmptyStruct>.TryGetFrom(tree.States, out var states))
                return;
            foreach (Tank tank in tree.Modules.Get<Tank>())
                if (tank.Parent?.FullPart.Template.Id == SpiffLayout.TankPartId)
                    tank.Refill(states);
            tree.RecomputeTotalFillFraction();
            tree.Moles.GetMutableGlobalStateForInitialization().ValuesUpdated = true;
            tree.PerformanceSequences.SetDirty();
            // UpdateVehicleConfiguration ran before the fill: without this the vehicle keeps its empty-tank mass
            // (measured in game: 170 kg instead of 212 kg, TWR 3.75 instead of 3.0) until something else
            // recomputes it.
            kitten.RecomputeMassAfterSupplyChange();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"spacecat-spiff: filling the tank failed: {ex.Message}");
        }
    }
}
