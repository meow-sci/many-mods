using System;
using KSA;

namespace MeowSci.TheDish.Game;

/// <summary>The comms numbers of a dish's vessel, read from the game's network: the window and the harness show these.</summary>
internal readonly struct LinkReadout
{
    private static readonly CommsHop[] Hops = new CommsHop[8];

    private LinkReadout(CommsSignal signal, CommsHop firstHop, int relaying, double charge, double capacity, double relayWatts,
        double rangePower)
    {
        Signal = signal;
        FirstHop = firstHop;
        Relaying = relaying;
        ChargeJoules = charge;
        CapacityJoules = capacity;
        RelayWatts = relayWatts;
        RangePowerMeters = rangePower;
    }

    /// <summary>The game's answer, with the reason when there is no link.</summary>
    public CommsSignal Signal { get; }

    public bool Connected => Signal.Status == SignalStatus.Connected;

    /// <summary>The next hop home; default when there is no link.</summary>
    public CommsHop FirstHop { get; }

    /// <summary>The first hop's length over the longest it could be, 0 to 1.</summary>
    public double RangeUsed => FirstHop.Range > 0.0 ? FirstHop.Distance / FirstHop.Range : 0.0;

    /// <summary>Craft whose way home goes through this vessel, at any hop.</summary>
    public int Relaying { get; }

    /// <summary>The whole vessel's batteries.</summary>
    public double ChargeJoules { get; }

    public double CapacityJoules { get; }

    public double ChargeFraction => CapacityJoules > 0.0 ? ChargeJoules / CapacityJoules : 0.0;

    public double RelayWatts { get; }

    /// <summary>How long the charge lasts with the relay on and nothing else.</summary>
    public double RelaySeconds => RelayWatts > 0.0 ? ChargeJoules / RelayWatts : double.PositiveInfinity;

    public double RangePowerMeters { get; }

    public static LinkReadout Of(Dish dish)
    {
        Vehicle vehicle = dish.Vehicle;
        bool connected = vehicle.Signal.Status == SignalStatus.Connected && CommsNetwork.PathHome(vehicle, Hops) > 0;
        double charge = 0.0, capacity = 0.0;
        ReadOnlySpan<BatteryState> states = vehicle.Parts.Batteries.States;
        Span<Battery> batteries = vehicle.Parts.Batteries.Modules;
        for (int i = 0; i < batteries.Length; i++)
        {
            charge += states[batteries[i].StatesIdx].Charge.Value();
            capacity += batteries[i].MaximumCapacity.Value();
        }
        Antenna? antenna = null;
        Span<Antenna> antennas = dish.Part.Modules.Get<Antenna>();
        if (antennas.Length > 0) antenna = antennas[0];
        return new LinkReadout(CommsNetwork.Explain(vehicle), connected ? Hops[0] : default,
            CommsNetwork.RelayingFor(vehicle), charge, capacity, antenna?.RelayConsumed.Value() ?? 0.0,
            antenna?.RangePowerMeters ?? 0.0);
    }
}
