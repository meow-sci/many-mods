using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Architecture.Tests;

internal static class RegistryTests
{
    public static void Find_returns_null_after_withdraw()
    {
        var registry = new ContractRegistry();
        Check.Equal<IClockPace?>(null, registry.Find<IClockPace>(), "before any offer");
        var pace = new ClockPace();
        registry.Offer<IClockPace>(pace);
        Check.That(ReferenceEquals(pace, registry.Find<IClockPace>()), "the offered implementation is found");
        registry.Withdraw<IClockPace>(new ClockPace());
        Check.That(ReferenceEquals(pace, registry.Find<IClockPace>()), "withdrawing another implementation changes nothing");
        registry.Withdraw<IClockPace>(pace);
        Check.Equal<IClockPace?>(null, registry.Find<IClockPace>(), "after withdraw");
        registry.Withdraw<IClockPace>(pace);
    }
}
