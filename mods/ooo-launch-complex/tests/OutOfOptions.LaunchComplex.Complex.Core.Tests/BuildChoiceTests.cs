using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class BuildChoiceTests
{
    public static void Default_build_choices_open_blank_at_type_specific_sites()
    {
        var rover = BuildChoice.Default(true);
        var rocket = BuildChoice.Default(false);
        Check.That(rover.Valid && rocket.Valid, "both defaults are usable");
        Check.That(rover.Rover && !rocket.Rover, "orientation follows the chosen type");
        Check.That(rover.Site == BuildSite.ProvingGrounds && rocket.Site == BuildSite.Shed, "rover defaults to Jazzy and rocket to the VAB");
        Check.That(rover.Source == BuildSource.Blank && rocket.Source == BuildSource.Blank, "default blank craft");
    }

    public static void Rover_design_and_proving_grounds_are_rover_choices()
    {
        var rover = BuildChoice.Default(true) with { Site = BuildSite.ProvingGrounds, Source = BuildSource.ReadyMadeRover, Design = "MoonBuggy", ShowRoverSetup = true };
        Check.That(rover.Valid, "ready-made rover at Jazzy");
        Check.That(!(rover with { Rover = false }).Valid, "rocket cannot select a bundled rover or Jazzy");
        Check.That(!(rover with { Design = null }).Valid, "ready-made rover must name a design");
        Check.That(!(rover with { Source = BuildSource.Blank }).Valid, "blank craft must not carry a design name");
        Check.That((BuildChoice.Default(false) with { Site = BuildSite.LaunchPad, Source = BuildSource.SavedDesign }).Valid, "rocket saved design at the pad");
    }
}
