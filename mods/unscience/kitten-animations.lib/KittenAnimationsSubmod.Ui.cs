using System;
using System.Collections.Generic;
using System.Linq;
using KSA;
using MeowSci.KittenAnimationsLib.Ui;
using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib;

// The panel, apart from the rest of the submod because the unit tests compile that without the game's UI.
public sealed partial class KittenAnimationsSubmod
{
    private static readonly string[] TabNames = { "ANIMATIONS", "FACES", "STRENGTH", "GAME TUNING" };
    private int _tab;

    public void RenderContent()
    {
        var kittens = KittenAvatarAccessor.GetAllKittens();
        var controlledKitten = KittenAvatarAccessor.GetControlledKitten();
        if (TargetSection.Render(kittens, controlledKitten, _selectedKittenId, out var selectedKittenId))
            SelectTarget(selectedKittenId);
        ConsoleUi.Gap();

        var context = _context;
        if (context == null)
        {
            RenderNoTargetMessage(kittens, controlledKitten);
            return;
        }

        ConsoleUi.Tabs("ka-tabs", TabNames, ref _tab);
        ConsoleUi.Gap();
        switch (_tab)
        {
            case 0:
                PlaybackSection.Render(context);
                AnimationLibrarySection.Render(context);
                break;
            case 1: ExpressionSection.Render(context); break;
            case 2: StrengthSection.Render(context); break;
            default: TuningSection.Render(context); break;
        }
    }

    private void RenderNoTargetMessage(IReadOnlyCollection<KittenEva> kittens, KittenEva? controlledKitten)
    {
        if (_selectedKittenId != null)
        {
            // An available kitten binds in the next Update.
            if (!kittens.Any(k => string.Equals(k.Id, _selectedKittenId, StringComparison.Ordinal)))
                ConsoleUi.Hint($"{_selectedKittenId} is not on EVA. Pick another kitten, or wait until this one is back outside.");
        }
        else if (controlledKitten == null)
            ConsoleUi.Hint(kittens.Count > 0 ? "Pick a kitten, or take control of one." : "No kitten is on EVA.");
    }
}
