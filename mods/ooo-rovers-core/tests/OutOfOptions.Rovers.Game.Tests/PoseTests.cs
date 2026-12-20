using System.Numerics;
using System.Xml.Linq;
using MeowSci.OutOfOptions.Rovers.Lab;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The pose maths of the sub-parts (integration.md, "Looks"), on the lab's ready-made rovers with the sub-parts of the shipped XML.</summary>
internal static class PoseTests
{
    public static (string, Action)[] All =>
    [
        ("At rest every sub-part is where it was built", At_rest_as_built),
        ("The posed wheel's centre is the solver's hub within 1 mm at both ends of travel, steered", Hub_follows_solver),
        ("Corner arms meet the upright and the dampers aim at each other over the whole travel", Corner_arms_and_springs),
        ("A spinning wheel keeps its centre on the hub", Spin_keeps_centre),
        ("Scaled wheel and suspension poses follow the scaled mechanism", Scaled_poses_follow_mechanism),
    ];

    private static readonly Lazy<Dictionary<string, List<SubPartRest>>> SubParts = new(LoadSubParts);

    // Sub-part keys and pivots of every part, as the game reads them from the mod's XML.
    private static Dictionary<string, List<SubPartRest>> LoadSubParts()
    {
        string? path = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && path is null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "mods/ooo-rovers/assets/OutOfOptionsRovers.xml");
            if (File.Exists(candidate)) path = candidate;
        }
        if (path is null) throw new FileNotFoundException("OutOfOptionsRovers.xml");
        var result = new Dictionary<string, List<SubPartRest>>();
        foreach (XElement part in XDocument.Load(path).Root!.Elements("Part"))
        {
            var list = new List<SubPartRest>();
            foreach (XElement sub in part.Element("SubParts")?.Elements("SubPart") ?? [])
            {
                XElement? pos = sub.Element("Transform")?.Element("Position");
                float F(string n) => pos?.Attribute(n) is { } a ? float.Parse(a.Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                list.Add(new SubPartRest((string)sub.Attribute("Key")!, new Vector3(F("X"), F("Y"), F("Z")), Quaternion.Identity));
            }
            result[(string)part.Attribute("Id")!] = list;
        }
        return result;
    }

    private sealed record Built(Design Design, RoverRig Rig, RigLayout Layout, RigPose Pose, PosePlan Plan);

    private static Built Make(Design design)
    {
        var warnings = new List<string>();
        RoverRig rig = RigBuilder.Build(LabParts.Catalogue, design.Parts, design.Mass, design.Inertia, design.CentreOfMass, 1.62f, warnings,
            out RigLayout layout);
        var pose = new RigPose(rig);
        PosePlan plan = PosePlan.Build(rig, layout, design.Parts, design.CentreOfMass, LabParts.Catalogue,
            k => SubParts.Value.TryGetValue(design.Parts[k].PartId, out var list) ? list : null);
        return new Built(design, rig, layout, pose, plan);
    }

    private static IEnumerable<Built> Rovers() => [Make(ReadyMade.Surveyor()), Make(ReadyMade.Hauler()), Make(ReadyMade.Scout()), Make(ReadyMade.DuneRunner())];

    private static void At_rest_as_built()
    {
        foreach (Built b in Rovers())
        {
            Check.True(b.Plan.Items.Length > 0, $"{b.Design.Name}: something to pose");
            b.Pose.Update([], []);
            b.Plan.Pose(b.Pose, b.Rig, []);
            foreach (ref PoseItem it in b.Plan.Items)
            {
                Check.Near($"{b.Design.Name} part {it.Part} sub {it.Sub} ({it.Role}) moved at rest, m", Vector3.Distance(it.Position, it.PartPivot), 0, 1e-4);
                Check.Near($"{b.Design.Name} part {it.Part} sub {it.Sub} turned at rest", 1 - MathF.Abs(Quaternion.Dot(it.Rotation, it.RestRotation)), 0, 1e-5);
            }
        }
    }

    // Each coordinate at its lowest, then its highest, every steered wheel at its limit.
    private static IEnumerable<(string, float[], float[])> Extremes(RoverRig rig)
    {
        var steer = new float[rig.WheelCount];
        for (int i = 0; i < steer.Length; i++) steer[i] = rig.Wheels[i].SteerLimit;
        foreach (bool high in new[] { false, true })
        {
            var q = new float[rig.CoordCount];
            for (int c = 0; c < q.Length; c++) q[c] = high ? rig.Coords[c].Max : rig.Coords[c].Min;
            yield return (high ? "full bump" : "full droop", q, steer);
        }
    }

    private static void Hub_follows_solver()
    {
        foreach (Built b in Rovers())
        foreach (var (name, q, steer) in Extremes(b.Rig))
        {
            b.Pose.Update(q, steer);
            b.Plan.Pose(b.Pose, b.Rig, []);
            int found = 0;
            foreach (ref PoseItem it in b.Plan.Items)
            {
                if (it.Role != PoseRole.Spinning || it.Part != b.Layout.WheelParts[it.Wheel]) continue;
                // The wheel's spinning sub-part pivots on the wheel's centre.
                Vector3 centre = PosePlan.InRover(it, Vector3.Zero);
                Check.Near($"{b.Design.Name} {name}: wheel {it.Wheel} centre from the solver's hub, m", Vector3.Distance(centre, b.Pose.Hub(it.Wheel)), 0, 0.001);
                found++;
            }
            Check.True(found >= b.Rig.WheelCount, $"{b.Design.Name}: every wheel posed ({found} of {b.Rig.WheelCount})");
        }
    }

    private static void Corner_arms_and_springs()
    {
        foreach (Built b in new[] { Make(ReadyMade.Hauler()), Make(ReadyMade.DuneRunner()) })
        foreach (var (name, q, steer) in Extremes(b.Rig))
        {
            b.Pose.Update(q, steer);
            b.Plan.Pose(b.Pose, b.Rig, []);
            Span<PoseItem> items = b.Plan.Items;
            int arms = 0, aims = 0;
            foreach (ref PoseItem it in items)
            {
                if (it.Role == PoseRole.Arm)
                {
                    // The ball end as the arm carries it, and as the upright carries it (without steering).
                    WheelMount w = b.Rig.Wheels[it.Wheel];
                    Vector3 moved = Vector3.Transform(w.SteerPivot, b.Pose.WheelRotation(it.Wheel)) + b.Pose.WheelShift(it.Wheel) - w.SteerPivot;
                    Vector3 byArm = Vector3.Transform(it.Target, it.R) + it.T;
                    Check.Below($"{b.Design.Name} {name}: arm of wheel {it.Wheel} misses its ball joint by, m", Vector3.Distance(byArm, it.Target + moved), 0.03);
                    arms++;
                }
                else if (it.Role is PoseRole.AimFixed or PoseRole.AimFromArm && !it.ViaWheel)
                {
                    Vector3 pivot = Vector3.Transform(it.Pivot, it.R) + it.T;
                    Vector3 target = it.Role == PoseRole.AimFromArm ? it.Target : Vector3.Transform(it.Target, items[it.Via].R) + items[it.Via].T;
                    Vector3 axis = Vector3.Normalize(Vector3.Transform(it.Target - it.Pivot, it.R));
                    Check.Below($"{b.Design.Name} {name}: damper aims off by", 1 - Vector3.Dot(axis, Vector3.Normalize(target - pivot)), 1e-5);
                    aims++;
                }
            }
            Check.True(arms >= 2 * b.Rig.WheelCount && aims >= 3 * b.Rig.WheelCount, $"{b.Design.Name}: arms {arms}, dampers and coils {aims}");
        }
    }

    private static void Spin_keeps_centre()
    {
        Built b = Make(ReadyMade.Surveyor());
        var spin = new float[b.Rig.WheelCount];
        Array.Fill(spin, 1.3f);
        b.Pose.Update([], []);
        b.Plan.Pose(b.Pose, b.Rig, spin);
        foreach (ref PoseItem it in b.Plan.Items)
        {
            if (it.Role != PoseRole.Spinning) continue;
            Check.Near($"spun sub-part {it.Sub} of part {it.Part} pivot, m", Vector3.Distance(PosePlan.InRover(it, Vector3.Zero), it.Pivot), 0, 1e-4);
            Check.Above("and it is turned", 1 - MathF.Abs(Quaternion.Dot(it.Rotation, it.RestRotation)), 0.01);
        }
    }

    private static void Scaled_poses_follow_mechanism()
    {
        foreach (Design design in new[] { ReadyMade.MoonBuggy(), ReadyMade.Surveyor() })
        foreach (float scale in new[] { 0.5f, 2f })
        {
            float volume = scale * scale * scale;
            Built b = Make(design with
            {
                Parts = design.Parts.Select(p => p with { Position = p.Position * scale, Scale = scale }).ToArray(),
                CentreOfMass = design.CentreOfMass * scale, Mass = design.Mass * volume,
                Inertia = design.Inertia * (volume * scale * scale),
            });
            foreach (var (_, q, steer) in Extremes(b.Rig))
            {
                b.Pose.Update(q, steer);
                b.Plan.Pose(b.Pose, b.Rig, Enumerable.Repeat(1.3f, b.Rig.WheelCount).ToArray());
                int count = 0;
                foreach (ref PoseItem it in b.Plan.Items)
                {
                    if (it.Role != PoseRole.Spinning || it.Part != b.Layout.WheelParts[it.Wheel]) continue;
                    Check.Near("scaled spinning wheel centre", Vector3.Distance(PosePlan.InRover(it, Vector3.Zero), b.Pose.Hub(it.Wheel)), 0, 0.002);
                    count++;
                }
                Check.True(count >= b.Rig.WheelCount, "every wheel is posed");
            }
        }
    }
}
