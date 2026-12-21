namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

public enum BuildSite { Shed, LaunchPad, ProvingGrounds }

public enum BuildSource { Blank, SavedDesign, ReadyMadeRover }

/// <summary>The player's choices before opening the native editor.</summary>
public readonly record struct BuildChoice(bool Rover, BuildSite Site, BuildSource Source, string? Design, bool ShowRoverSetup)
{
    public static BuildChoice Default(bool rover) => new(rover, rover ? BuildSite.ProvingGrounds : BuildSite.Shed, BuildSource.Blank, null, false);

    public bool Valid => Enum.IsDefined(Site) && Enum.IsDefined(Source)
        && (Rover || Site != BuildSite.ProvingGrounds && Source != BuildSource.ReadyMadeRover && !ShowRoverSetup)
        && (Source == BuildSource.ReadyMadeRover ? !string.IsNullOrWhiteSpace(Design) : Design == null);
}
