using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

internal static class InspectionTests
{
    internal static readonly (string, Action)[] All =
    [
        ("Rover cameras cover every wheel and each suspension once on all seven designs", Coverage),
        ("Rover camera defaults frame hubs and pivots in the assembly frame, even with a rotated core", Framing),
        ("Rover camera drag only rotates the sightline and reopening restores the exact default", Turning),
    ];

    private static (RoverRig Rig, RigLayout Layout, InspectionView[] Views) Build(Design design)
    {
        var rig = RigBuilder.Build(LabParts.Catalogue, design.Parts, design.Mass, design.Inertia,
            design.CentreOfMass, 1.62f, [], out var layout);
        return (rig, layout, InspectionView.Build(rig, layout, design.CentreOfMass));
    }

    private static void Coverage()
    {
        foreach (var design in ReadyMade.All)
        {
            var (rig, layout, views) = Build(design);
            Check.True(views.Length == rig.WheelCount + layout.JointParts.Distinct().Count(), design.Name);
            Check.True(views.Select(v => v.Part).Distinct().Count() == views.Length, "one camera per part");
            Check.True(views.Select(v => v.Label).Distinct().Count() == views.Length, "unambiguous labels");
            Check.True(views.Take(rig.WheelCount).All(v => !v.Suspension && layout.WheelParts.Contains(v.Part)), "wheels");
            Check.True(views.Skip(rig.WheelCount).All(v => v.Suspension && layout.JointParts.Contains(v.Part)), "suspensions");
            Check.True(views[0].Label.EndsWith("Front left", StringComparison.Ordinal), "front left first");
            var positions = InspectionView.WheelPositions(rig);
            for (int i = 0; i < rig.WheelCount; i++)
            {
                var view = views.Single(v => v.Part == layout.WheelParts[i]);
                Check.True(view.Label == $"W{i + 1}  {positions[i].Name}", "telemetry and camera label agree");
            }
        }
    }

    private static void Framing()
    {
        var turn = Quaternion.CreateFromYawPitchRoll(1.1f, .7f, -.4f);
        foreach (var design in ReadyMade.All)
        {
            var (rig, layout, _) = Build(design);
            var rotated = new RigLayout { Frame = turn, WheelParts = layout.WheelParts, JointParts = layout.JointParts };
            var views = InspectionView.Build(rig, rotated, design.CentreOfMass);
            foreach (var view in views)
            {
                void Visible(Vector3 point)
                {
                    var direction = Vector3.Transform(point, turn) + design.CentreOfMass - view.Eye;
                    float depth = Vector3.Dot(direction, view.Forward);
                    float height = depth * MathF.Tan(InspectionView.FieldOfView * MathF.PI / 360f);
                    float x = Vector3.Dot(direction, Vector3.Cross(view.Forward, view.Up));
                    float y = Vector3.Dot(direction, view.Up);
                    Check.True(depth > .1f && MathF.Abs(x) <= 1.5f * height && MathF.Abs(y) <= height,
                        $"{design.Name} {view.Label}: depth {depth}, normalized ({x / height}, {y / height})");
                }

                if (view.Suspension)
                {
                    for (int j = 0; j < rig.JointCount; j++)
                        if (layout.JointParts[j] == view.Part) Visible(rig.Joints[j].Pivot);
                    foreach (var wheel in rig.Wheels)
                        if (wheel.Joint >= 0 && layout.JointParts[wheel.Joint] == view.Part) Visible(wheel.Hub);
                }
                else
                {
                    var wheel = rig.Wheels[Array.IndexOf(layout.WheelParts, view.Part)];
                    Visible(wheel.Hub);
                    Visible(wheel.Hub + wheel.Wheel.Radius * Vector3.UnitX);
                    Visible(wheel.Hub - wheel.Wheel.Radius * Vector3.UnitX);
                }
            }
        }
    }

    private static void Turning()
    {
        foreach (var view in Build(ReadyMade.MoonBuggy()).Views)
        {
            var eye = view.Eye;
            var (forward, up) = view.Look(30, InspectionView.MaxPitch);
            Check.Near("orthogonal", Vector3.Dot(forward, up), 0, 1e-5);
            Check.Near("unit sightline", forward.Length(), 1, 1e-5);
            Check.True(Vector3.Dot(forward, view.Up) > .99f, "pitch up");
            Check.True(Vector3.Dot(forward, Vector3.Cross(view.Forward, view.Up)) > 0, "yaw right");
            Check.True(eye == view.Eye && view.Look(0, 0) == (view.Forward, view.Up), "fixed eye and default");
        }
    }
}
