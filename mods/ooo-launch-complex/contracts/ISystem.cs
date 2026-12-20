namespace MeowSci.OutOfOptions.LaunchComplex.Contracts;

/// <summary>One stopgap system of ooo-launch-complex, started and stopped by the entry project on its own.</summary>
public interface ISystem
{
    /// <summary>Short id, also the folder and the exit page name: "rovers".</summary>
    string Id { get; }

    /// <summary>The name players see: "Rovers".</summary>
    string Title { get; }

    SystemState State { get; }

    /// <summary>One line for the player when <see cref="SystemState.Unavailable"/>.</summary>
    string? Problem { get; }

    /// <summary>Throws on failure; the host then rolls back with <see cref="Stop"/>.</summary>
    void Start();

    /// <summary>Undoes every patch and registration; safe to call twice.</summary>
    void Stop();
}
