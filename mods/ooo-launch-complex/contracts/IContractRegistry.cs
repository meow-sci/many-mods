namespace MeowSci.OutOfOptions.LaunchComplex.Contracts;

/// <summary>Finds contracts. The only way one system reaches another. Main thread only.</summary>
public interface IContractRegistry
{
    void Offer<T>(T implementation) where T : class;

    void Withdraw<T>(T implementation) where T : class;

    /// <summary>Null when no system offers it, for instance because the system is off.</summary>
    T? Find<T>() where T : class;
}
