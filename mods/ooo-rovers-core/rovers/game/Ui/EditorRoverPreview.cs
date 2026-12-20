using System.Runtime.CompilerServices;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>The shared editor setup and wheel-menu preview. Rebuild only when the craft or its placement changes.</summary>
internal sealed class EditorRoverPreview
{
    private static readonly ConditionalWeakTable<PartTree, EditorRoverPreview> Previews = new();
    private RoverRegistry? _registry;
    private long _signature;

    public (RoverRig Rig, RigLayout Layout)? Built { get; private set; }
    public int Core { get; private set; } = -1;
    public int Cores { get; private set; }
    public int Batteries { get; private set; }
    public int Motors { get; private set; }
    public int Suspensions { get; private set; }
    public int WheelsFound { get; private set; }
    public int Wheels { get; private set; }
    public int Driven { get; private set; }
    public int Revision { get; private set; }
    public string Summary { get; private set; } = "";
    public string DisplaySummary { get; private set; } = "";
    public IReadOnlyList<string> Warnings { get; private set; } = [];
    public IReadOnlyList<string> Setup { get; private set; } = [];

    public static EditorRoverPreview For(PartTree tree, RoverRegistry registry)
    {
        EditorRoverPreview preview = Previews.GetOrCreateValue(tree);
        long signature = PartScan.EditorSignature(tree);
        if (ReferenceEquals(preview._registry, registry) && preview._signature == signature) return preview;
        preview.Rebuild(tree, registry);
        preview.Revision++;
        preview._registry = registry;
        preview._signature = signature;
        return preview;
    }

    private void Rebuild(PartTree tree, RoverRegistry registry)
    {
        Built = null;
        Core = -1;
        Cores = Batteries = Motors = Suspensions = WheelsFound = Wheels = Driven = 0;
        var warnings = new List<string>();
        if (PartScan.Scan(tree.Parts, registry.Parts) is { } scan)
        {
            Core = scan.Core;
            Cores = scan.Cores;
            Batteries = scan.Batteries;
            Motors = scan.Motors;
            Suspensions = scan.Suspensions;
            WheelsFound = scan.Wheels.Length;
            RoverRig rig = PartScan.PreviewRig(tree, registry.Catalogue, scan, warnings, out var map);
            Built = (rig, map);
            Wheels = rig.WheelCount;
            foreach (var wheel in rig.Wheels) if (wheel.Motor is not null) Driven++;
        }
        else
        {
            // PartScan deliberately returns null without a wheel. Still inspect an unfinished craft's rover parts.
            var parts = tree.Parts;
            for (int i = 0; i < parts.Length; i++)
                switch (registry.Parts.FamilyOf(parts[i].Template.Id))
                {
                    case RoverPartList.Family.Core:
                        if (Core < 0) Core = i;
                        Cores++;
                        break;
                    case RoverPartList.Family.Battery: Batteries++; break;
                    case RoverPartList.Family.Motor: Motors++; break;
                    case RoverPartList.Family.Suspension: Suspensions++; break;
                }
        }
        if (Cores > 0 && Batteries == 0) warnings.Insert(0, "No rover battery fitted. Check stored electricity for range.");
        if (Wheels == 1) warnings.Insert(0, "One wheel only: it will not stand.");
        if (Cores > 0 && Driven == 0 && Wheels > 0) warnings.Insert(0, "No wheel has a motor: it rolls but cannot drive.");
        Summary = $"{WheelsFound} {(WheelsFound == 1 ? "wheel" : "wheels")} found, {Wheels} in the rig, {Driven} driven; "
            + $"{Cores} {(Cores == 1 ? "core" : "cores")}, {Batteries} {(Batteries == 1 ? "battery" : "batteries")}, "
            + $"{Motors} {(Motors == 1 ? "motor" : "motors")}, {Suspensions} {(Suspensions == 1 ? "suspension" : "suspensions")}.";
        Warnings = warnings;
        DisplaySummary = $"{Wheels} {(Wheels == 1 ? "wheel" : "wheels")}, {Driven} driven, {Cores} {(Cores == 1 ? "core" : "cores")}, "
            + $"{Batteries} rover {(Batteries == 1 ? "battery" : "batteries")}, {Motors} {(Motors == 1 ? "motor" : "motors")}, "
            + $"{Suspensions} {(Suspensions == 1 ? "suspension" : "suspensions")}.";
        if (WheelsFound != Wheels) DisplaySummary += $" Only {Wheels} of {WheelsFound} wheels are simulated.";
        Setup = [Summary, .. warnings];
    }
}
