using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// KSA seams only the shipped KSA.dll can prove, for Spacecat Spiff (docs/upgrade-ksa/mods/spacecat-spiff.md).
/// Each block names the KSA build that introduced the shape it pins.
/// </summary>
internal static class Program
{
    // Must match SpiffConnectorPatches.ConstructorParameters (the private constructor it patches).
    private static readonly string[] PrivatePartConstructor =
    {
        "System.String", "KSA.PartTemplate", "KSA.PartInstance", "KSA.TransformDataReference`1[KSA.SubPartTemplate]", "KSA.Part", "KSA.TransformReference",
        "System.Int32", "System.Int32", "System.Int32", "KSA.Part", "System.Boolean",
    };

    private static int Main()
    {
        using var probe = KsaAssemblyProbe.TryOpen("Spacecat Spiff seam checks");
        if (probe == null) return 0;
        PartConstructors(probe);
        StaleConnectors(probe);
        RcsCache(probe);
        Serializer(probe);
        Gauges(probe);
        FrameHookAndEva(probe);
        AirTorque(probe);
        Console.WriteLine("PASS: Spacecat Spiff seams on the real KSA.dll: Part constructor chain (5707), stale-connector drop (5866), RCS cache reset (5807), part serializer overloads (5939), gauge context (6121), vehicle-solver step and EVA door, air torque (6067)");
        return 0;
    }

    // 5707: every Part constructor reaches one private constructor; the anchor restore patches it.
    private static void PartConstructors(KsaAssemblyProbe probe)
    {
        var constructors = probe.Constructors("KSA.Part");
        var seam = constructors.SingleOrDefault(c => c.Parameters.SequenceEqual(PrivatePartConstructor));
        Require(seam != null && !seam.IsPublic, "Part has the private 11-argument constructor Spacecat Spiff patches");
        foreach (var signature in new[]
        {
            new[] { "KSA.PartInstance", "KSA.Part" },                                   // save load
            new[] { "System.String", "KSA.PartTemplate", "KSA.TransformDataReference`1[KSA.SubPartTemplate]", "KSA.Part" }, // runtime creation
            new[] { "KSA.Part", "KSA.Part" },                                           // PartCloner copies
        })
        {
            var constructor = constructors.SingleOrDefault(c => c.IsPublic && c.Parameters.SequenceEqual(signature));
            Require(constructor != null, $"Part({string.Join(", ", signature)}) exists");
        }
        foreach (var constructor in constructors.Where(c => !ReferenceEquals(c, seam)))
            Require(ReachesSeam(constructor, constructors, seam!, new HashSet<string>()),
                $"Part({string.Join(", ", constructor.Parameters)}) chains to the private constructor");
    }

    private static bool ReachesSeam(KsaAssemblyProbe.Constructor constructor, List<KsaAssemblyProbe.Constructor> all,
        KsaAssemblyProbe.Constructor seam, HashSet<string> visited)
    {
        if (!visited.Add(string.Join(",", constructor.Parameters))) return false;
        foreach (var chain in constructor.ChainsTo)
        {
            if (chain.SequenceEqual(seam.Parameters)) return true;
            var next = all.SingleOrDefault(c => c.Parameters.SequenceEqual(chain));
            if (next != null && ReachesSeam(next, all, seam, visited)) return true;
        }
        return false;
    }

    // 5866: both load paths drop saved connector indices beyond the template count before construction;
    // SpiffStaleConnectorGuard patches this exact method.
    private static void StaleConnectors(KsaAssemblyProbe probe)
    {
        Require(probe.CallsOf("KSA.PartInstance", "DropStaleConnectors").Count == 1, "PartInstance.DropStaleConnectors has one overload");
        Require(probe.MethodsCalling("KSA.CelestialSystem", "KSA.PartInstance::DropStaleConnectors").Contains("DeserializeSave"),
            "world load drops stale connectors in CelestialSystem.DeserializeSave");
        Require(probe.MethodsCalling("KSA.UncompressedVehicleSave", "KSA.PartInstance::DropStaleConnectors").Contains("Load"),
            "blueprint load drops stale connectors in UncompressedVehicleSave.Load");
    }

    // 5807: RecomputeRocketControls resets the thruster global state to Zero, so
    // SpiffRcsOrientationPatches.InvalidateCache runs the pending recompute (EnsureDerived) first.
    private static void RcsCache(KsaAssemblyProbe probe) =>
        Require(probe.CallsOf("KSA.PartTree", "RecomputeRocketControls").Single().Contains("KSA.ThrusterControllerGlobalState::get_Zero")
                && probe.CallsOf("KSA.PartTree", "EnsureDerived").Count == 1
                && probe.CallsOf("KSA.PartTree", "FlushDirtyDerived").Single().Contains("KSA.PartTree::EnsureDerived"),
            "rocket-control recompute resets the thruster cache to Zero and runs through EnsureDerived");

    // 5939: the internal recursive serializer gained EditorSnapshot.PreviousTransforms;
    // SpiffConnectorPatches resolves exactly this overload.
    private static void Serializer(KsaAssemblyProbe probe)
    {
        string[] serialize = ["System.UInt32&", "KSA.PartInstance", "System.Boolean", "KSA.EditorSnapshot+PreviousTransforms"];
        var overloads = probe.ParameterTypes("KSA.Part", "GetReferenceWithChildren");
        Require(overloads.Count == 2 && overloads.Any(p => p.SequenceEqual(serialize)) && overloads.Any(p => p.SequenceEqual(["System.UInt32&"])),
            "Part.GetReferenceWithChildren has the public (ref uint) and internal (ref uint, PartInstance, bool, PreviousTransforms) overloads");
        Require(probe.CallsOf("KSA.Part", "GetReferenceWithChildren").Count(calls => calls.Contains("KSA.Part::GetReferenceWithChildren")) == 2,
            "both overloads reach the internal serializer, so the postfix runs once per node");
        Require(probe.MethodsCalling("KSA.PartTree", "KSA.Part::GetReferenceWithChildren").Contains("Serialize"),
            "PartTree.Serialize (saves, copies, editor snapshots) serializes through the patched overload");
    }

    // 6067 gauge refactor: the EVA/Vehicle switch lives in a static GaugeCanvas method that
    // SpiffFlightComputerPatches transpiles; 6121 (r6073) renamed it to IsVisibleIn and added the AND/OR match.
    private static void Gauges(KsaAssemblyProbe probe)
    {
        Require(probe.ParameterTypes("KSA.GaugeCanvas", "IsVisibleIn").Single()
                .SequenceEqual(["System.Collections.Generic.List`1[KSA.GaugeVisibilityFlag]", "KSA.GaugeContextMatch"]),
            "GaugeCanvas.IsVisibleIn(List<GaugeVisibilityFlag>, GaugeContextMatch) exists once");
        Require(probe.CallsOf("KSA.GaugeCanvas", "IsContextVisible").Single().SequenceEqual(["KSA.GaugeCanvas::IsVisibleIn"])
                && probe.CallsOf("KSA.GaugeComponent", "IsContextVisible").Single().Contains("KSA.GaugeCanvas::IsVisibleIn"),
            "canvas and component context checks both delegate to IsVisibleIn");
    }

    // SpiffFrameHook prefixes Universe.ExecuteNextVehicleSolvers; the test bridge's spiff.eva calls
    // EVADoor.PerformEvaForSeat.
    private static void FrameHookAndEva(KsaAssemblyProbe probe)
    {
        Require(probe.ParameterTypes("KSA.Universe", "ExecuteNextVehicleSolvers").Count == 1,
            "Universe.ExecuteNextVehicleSolvers exists once (SpiffFrameHook's prefix target)");
        Require(probe.ParameterTypes("KSA.EVADoor", "PerformEvaForSeat").Single().SequenceEqual(["KSA.Vehicle", "KSA.IVASeat"]),
            "EVADoor.PerformEvaForSeat(Vehicle, IVASeat) exists once (spiff.eva)");
    }

    // SpiffAeroPatches takes the torque ComputeAerodynamicLoads adds back out, for the vehicle whose part tree the static
    // ComputeDerivatives was given. New callers or another torque source in there would change who or what it cancels.
    private static void AirTorque(KsaAssemblyProbe probe)
    {
        Require(probe.ParameterTypes("KSA.PhysicsStates", "ComputeAerodynamicLoads").Count == 1
                && probe.ParameterTypes("KSA.PhysicsStates", "ComputeAerodynamicLoads").Single().Contains("KSA.Disturbances&")
                && probe.ParameterNames("KSA.PhysicsStates", "ComputeAerodynamicLoads").Single().Contains("disturbances"),
            "PhysicsStates.ComputeAerodynamicLoads(..., ref Disturbances disturbances, ...) exists once");
        Require(probe.MethodsCalling("KSA.PhysicsStates", "KSA.PhysicsStates::ComputeAerodynamicLoads").SequenceEqual(["ComputeDerivatives"]),
            "only ComputeDerivatives computes aerodynamic loads");
        Require(probe.ParameterTypes("KSA.PhysicsStates", "ComputeDerivatives").Count == 2
                && probe.ParameterNames("KSA.PhysicsStates", "ComputeDerivatives").All(names => names.Last() == "parts"),
            "ComputeDerivatives has an instance and a static overload that end in the part tree");
        Require(probe.CallsOf("KSA.PhysicsStates", "ComputeAerodynamicLoads").Single().Count(c => c == "KSA.Disturbances::AddPureTorqueBody") == 1,
            "the air's torque is added once, apart from its force");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
    }
}
