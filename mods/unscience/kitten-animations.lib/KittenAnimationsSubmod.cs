using System;
using System.Linq;
using KSA;
using MeowSci.KittenAnimationsLib.Ui;
using MeowSci.KsaAbstractions;

namespace MeowSci.KittenAnimationsLib;

/// <summary>
/// Animation panel for a selected EVA kitten: plays any clip the game loaded for it, triggers facial
/// expressions, and exposes the blend weights and locomotion tuning that decide how hard each
/// animation lands.
/// </summary>
public sealed partial class KittenAnimationsSubmod : ISubmod, MeowSci.KsaAbstractions.Persistence.ISaveParticipantSource
{
    public string Name => "Kitten Animations";
    public string Tooltip => "Play any animation or face on a kitten that is on EVA.";

    private readonly Random _random = new();

    private AnimationUiContext? _context;
    private string? _selectedKittenId;

    public void Initialize()
    {
        KittenAnimationPatches.Drivers = _drivers;
        _originalTuning = SavedAnimationTuning.Capture();
    }

    public void Update(double dt)
    {
        try
        {
            UpdateTargets(dt);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"kitten-animations: Error in Update: {ex.Message}");
            _context = null;
        }
    }

    public void Dispose()
    {
        ResetAnimations();
        if (ReferenceEquals(KittenAnimationPatches.Drivers, _drivers))
            KittenAnimationPatches.Drivers = null;
    }

    private KittenEva? ResolveTargetKitten()
    {
        return _selectedKittenId == null
            ? KittenAvatarAccessor.GetControlledKitten()
            : KittenAvatarAccessor.FindKitten(_selectedKittenId);
    }

    public (bool Active, float Length, float Sample) InspectDance(bool play)
    {
        var ui = _context ?? throw new InvalidOperationException("Select an EVA kitten first.");
        var entry = ui.Catalog.Groups.SelectMany(g => g.Entries)
            .SingleOrDefault(e => e.Source == KittenAnimationDriver.DanceSource) ?? throw new InvalidOperationException("Windmill Floss is missing.");
        if (play) ui.Driver.Play(entry);
        var clip = (IOneShot)entry.Animation;
        return (ui.Driver.OverrideActive && ReferenceEquals(ui.Driver.ForcedAnimation, clip),
            clip.AnimLength, clip.LastSample);
    }

    private void SelectTarget(string? kittenId)
    {
        if (string.Equals(_selectedKittenId, kittenId, StringComparison.Ordinal)) return;

        _context = null;
        _selectedKittenId = kittenId;
        Update(0);
    }
}
