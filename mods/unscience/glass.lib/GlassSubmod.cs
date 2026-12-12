using System;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.GlassLib;

public sealed partial class GlassSubmod : ISubmod
{
    public string Name => "Glass - Camera Lens";
    public string Tooltip => "Adjusts camera field of view with preset lens options from telephoto to fisheye.";

    private readonly ConsoleFilterCombo _lens = new("glass-lens");
    private int _fov = 50;
    private int _selectedPresetIndex = 0; // 0 = Game Default

    private static readonly (string Name, int Fov)[] Presets = new[]
    {
        ("Game Default", 50),
        ("Super Telephoto (200mm)", 15),
        ("Telephoto (135mm)", 20),
        ("Portrait (85mm)", 30),
        ("Standard (50mm)", 50),
        ("Wide Angle (28mm)", 75),
        ("Ultra Wide (16mm)", 100),
        ("Fisheye (10mm)", 120),
    };

    public void Initialize() { }

    public void Update(double dt)
    {
        try { FovController.ApplyFov(); }
        catch (Exception ex) { Console.WriteLine($"unscience/glass: Error applying FOV override: {ex.Message}"); }
    }

    public void RenderContent()
    {
        ConsoleUi.Section("Lens", first: true);
        string preview = _selectedPresetIndex >= 0 ? Presets[_selectedPresetIndex].Name : "Custom";
        if (_lens.Row("Lens", Presets, static p => p.Name, _selectedPresetIndex, out int picked, preview))
        {
            _selectedPresetIndex = picked;
            _fov = Presets[picked].Fov;
            FovController.SetFov(_fov);
        }
        if (ConsoleUi.DragIntRow("Field of view", "glass-fov", ref _fov, 10, 200, 1f, " deg"))
        {
            FovController.SetFov(_fov);
            _selectedPresetIndex = FindPresetIndex(_fov);
        }
        ConsoleUi.Readout("Camera now", ConsoleUi.Number(FovController.GetCurrentFovDegrees(), 1, " deg"));
    }

    private int FindPresetIndex(int fov)
    {
        for (int i = 0; i < Presets.Length; i++)
            if (Presets[i].Fov == fov) return i;
        return -1;
    }

    public void Dispose()
    {
        FovController.DisableOverride();
    }
}
