using System.Runtime.InteropServices;
using Brutal.Numerics;
using KSA;
using KSA.Deformation;

namespace OutOfOptions.CarbonNiteNite;

internal readonly record struct Readout(string Text, uint Color, int Scan = -8)
{
    internal const uint Amber = 0xff961c, Cyan = 0x1edaff;
    internal const string Hearts = "♥♥♥";
    internal static Readout Cycle(double t, bool waking, string name, double duration)
    {
        if (waking)
        {
            uint intensity = (uint)(195 + 60 * Math.Cos(t * 12 * Math.PI));
            return new("THAWING", (intensity << 16) | ((intensity * 3 / 5) << 8) | 16);
        }
        if (t < Cryotube.ReachStart)
            return new(name, t is < .014 or (> .024 and < .034) or (> .051 and < .058) ? 0x492508u : Amber);
        // Contact starts the 961 ms voice line. Pulse the same cached dots twice.
        double elapsed = (t - Cryotube.Contact) * duration;
        if (elapsed is >= 0 and < .961)
            return new(Hearts, elapsed is < .33 or (>= .48 and < .81) ? 0xff285au : 0x8e0827u);
        if (t < Cryotube.Docked) return new("GRABBING", Amber);
        if (t < .84) return new("SEALING", Cyan);
        return new("-196°C", 0x75ceff, (int)((t - .84) / .16 * (DotMatrix.Width + 6)) - 3);
    }
}

public sealed partial class Cryotube
{
    private static PartModel? dotModel;
    private DotMatrix? panel;
    private double previewUntil;

    public static void LoadDisplay() => dotModel = PartModel.Get(
        (PartModelModule.Template)ModLibrary.Get<SubPartTemplate>("CNN_Dot_Visual").Components[0]);
    public static void UnloadDisplay() => dotModel = null;

    public void Preview() => previewUntil = Program.GetPlayerTime() + .25;

    internal Readout Message(double now)
    {
        if (Busy) return Readout.Cycle(progress, Waking, Selection ?? "KITTEN", duration);
        if (Occupant is { } kitten) return new(kitten.Name, Frozen ? Readout.Cyan : Readout.Amber);
        if (now < previewUntil && Selection != null) return new(Selection, Readout.Amber);
        return new("VACANT", 0xa92113);
    }

    private void DrawDisplay(in double4x4 matrix, IViewport viewport, bool recording)
    {
        if (dotModel == null) return;
        var center = new double3(.873, 0, -1.0005).Transform(matrix);
        if (double3.Dot(center, new double3(matrix.M31, matrix.M32, matrix.M33)) <= 0) return;
        var camera = viewport.GetCamera();
        var clip = camera.EgoToClip(center);
        if (clip.W <= 0) return;
        double projected = Math.Abs(camera.MVP.projection.M22) * Parent.ScaleTotal.X;
        if (.064 * projected * viewport.Size.Y < 10 * clip.W ||
            Math.Max(Math.Abs(clip.X), Math.Abs(clip.Y)) > clip.W + .32 * projected) return;

        var now = Program.GetPlayerTime();
        var message = Message(now);
        var display = panel ??= new DotMatrix();
        display.Layout(message.Text, now);
        if (display.Count == 0) return;

        if (recording) Performance.AddDots(display.Count);
        // Append to the game's shared indirect draw, keeping both instance streams in lockstep.
        var data = PartModel.ViewportData.Get(dotModel, viewport);
        int start = data.InstanceList.Count;
        CollectionsMarshal.SetCount(data.InstanceList, start + display.Count);
        CollectionsMarshal.SetCount(data.DentInstanceList, start + display.Count);
        CollectionsMarshal.AsSpan(data.DentInstanceList)[start..].Fill(PerInstanceDent.Undented);
        display.Write(CollectionsMarshal.AsSpan(data.InstanceList)[start..], in matrix, center, message);
    }
}
