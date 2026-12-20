using System;
using System.Collections.Generic;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex;

/// <summary>One implementation per contract type. Main thread only, like every contract call.</summary>
public sealed class ContractRegistry : IContractRegistry
{
    private readonly Dictionary<Type, object> _offers = [];

    /// <summary>A second, different offer of one contract is a mistake: two systems would answer the same question.</summary>
    public void Offer<T>(T implementation) where T : class
    {
        ArgumentNullException.ThrowIfNull(implementation);
        if (_offers.TryGetValue(typeof(T), out object? offered) && !ReferenceEquals(offered, implementation))
            throw new InvalidOperationException($"{typeof(T).Name} is already offered by {offered.GetType().Name}");
        _offers[typeof(T)] = implementation;
    }

    /// <summary>Only the implementation that was offered is taken back, so a late withdraw cannot remove a successor.</summary>
    public void Withdraw<T>(T implementation) where T : class
    {
        if (_offers.TryGetValue(typeof(T), out object? offered) && ReferenceEquals(offered, implementation))
            _offers.Remove(typeof(T));
    }

    public T? Find<T>() where T : class => _offers.TryGetValue(typeof(T), out object? offered) ? (T)offered : null;
}
