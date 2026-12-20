using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Architecture.Tests;

internal static class RegistryTests
{
    private interface ITestService { }
    private sealed class TestService : ITestService { }

    public static void Find_returns_null_after_withdraw()
    {
        var registry = new ContractRegistry();
        Check.Equal<ITestService?>(null, registry.Find<ITestService>(), "before any offer");
        var pace = new TestService();
        registry.Offer<ITestService>(pace);
        Check.That(ReferenceEquals(pace, registry.Find<ITestService>()), "the offered implementation is found");
        registry.Withdraw<ITestService>(new TestService());
        Check.That(ReferenceEquals(pace, registry.Find<ITestService>()), "withdrawing another implementation changes nothing");
        registry.Withdraw<ITestService>(pace);
        Check.Equal<ITestService?>(null, registry.Find<ITestService>(), "after withdraw");
        registry.Withdraw<ITestService>(pace);
    }
}
