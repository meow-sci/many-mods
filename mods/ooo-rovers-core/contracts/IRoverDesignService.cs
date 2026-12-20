namespace MeowSci.OutOfOptions.Contracts;

/// <summary>A named rover design and any reason it cannot be loaded with the current parts catalogue.</summary>
public readonly record struct RoverDesignChoice(string Name, string? Obstacle, string? Label = null);

/// <summary>Rover designs and setup offered to players while building a vehicle in the game's editor.</summary>
public interface IRoverDesignService
{
    IReadOnlyList<RoverDesignChoice> Designs();

    /// <summary>Loads a named ready-made design into the open editor. Replaces its assembly with Undo available.</summary>
    bool TryLoad(string name, out string message);

    /// <summary>Shows rover setup and the forward direction indication for the current editor assembly.</summary>
    void OpenSetup();
}
