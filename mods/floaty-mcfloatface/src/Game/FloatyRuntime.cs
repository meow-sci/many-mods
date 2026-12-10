using System;
using MeowSci.FloatyMcFloatface.Ui;
using MeowSci.KsaAbstractions;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>The running mod: its spawner, its window and the cabin view switches. Main thread only.</summary>
internal sealed class FloatyRuntime : IDisposable
{
    /// <summary>The owner name this mod registers its interior choices under.</summary>
    public const string Owner = "floaty-mcfloatface";

    private bool _showEveryInterior;

    public FloatyRuntime()
    {
        Window = new SpawnerWindow(this);
    }

    public IndicatorSpawner Spawner { get; } = new();

    public SpawnerWindow Window { get; }

    /// <summary>Draw the cabin of every vessel carrying a Floaty pod from outside (on by default).</summary>
    public bool ShowFloatyInteriors { get; set; } = true;

    /// <summary>Draw every vessel's cabin from outside, stock pods too (unscience's Kitchen Sink switch; off by default).</summary>
    public bool ShowEveryInterior
    {
        get => _showEveryInterior;
        set
        {
            if (_showEveryInterior == value)
                return;
            _showEveryInterior = value;
            if (IvaForceRender.IsInstalled)
                IvaForceRender.SetRequired(Owner, value);
        }
    }

    public void DrawUi() => Window.Draw();

    public void Dispose()
    {
        if (IvaForceRender.IsInstalled)
            IvaForceRender.SetRequired(Owner, false);
        _showEveryInterior = false;
    }
}
