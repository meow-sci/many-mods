namespace MeowSci.OutOfOptions.LaunchComplex.Contracts;

/// <summary>Whether a system works. <see cref="Unavailable"/> means it failed or was switched off; the rest carries on.</summary>
public enum SystemState { Stopped, Running, Unavailable }
