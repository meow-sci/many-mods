using KSA;

namespace MeowSci.ThugLife;

/// <summary>
/// One pair of kitten glasses switched on and off: <see cref="TurnOn"/> slides the preset pair in from off-screen
/// onto a kitten's face, <see cref="TurnOff"/> slides it back off-screen and the manager removes it when it lands.
/// Both slides use <see cref="KittenGlassesPreset.SlideSeconds"/> and the ease-out of <see cref="ThugLifeSlide"/>.
/// Off-screen means the main camera's view when the slide starts (<see cref="KittenGlassesPreset.OffscreenPoint"/>).
/// Game thread only; the consumer drives <see cref="ThugLifeRenderManager.Update"/> every frame.
/// </summary>
internal sealed class KittenGlassesToggle
{
    private readonly ThugLifeRenderManager _manager;
    private ThugLifeEntry? _on;
    private ThugLifeEntry? _leaving;

    public KittenGlassesToggle(ThugLifeRenderManager manager) => _manager = manager;

    /// <summary>The pair on (or sliding onto) a kitten; null when off or once it is sliding away.</summary>
    public ThugLifeEntry? Entry { get { Sync(); return _on; } }

    /// <summary>True from <see cref="TurnOn"/> until <see cref="TurnOff"/>, while the wearer exists.</summary>
    public bool IsOn => Entry != null;

    /// <summary>The kitten wearing the pair, or null.</summary>
    public Vehicle? Wearer => Entry?.Vehicle;

    /// <summary>True while the pair is sliding onto the face.</summary>
    public bool IsSlidingOn => Entry?.Slide != null;

    /// <summary>True while a pair turned off is still sliding away (it is removed when it lands).</summary>
    public bool IsSlidingOff { get { Sync(); return _leaving != null; } }

    /// <summary>Why the last <see cref="TurnOn"/> failed (the renderer's error), or null.</summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Slides the pair onto <paramref name="kitten"/>. A pair still sliding away from the same kitten turns
    /// round; a pair on another kitten slides off first. Returns false with <see cref="LastError"/> set when the
    /// renderer is unavailable.
    /// </summary>
    public bool TurnOn(KittenEva kitten)
    {
        Sync();
        if (_on != null && ReferenceEquals(_on.Vehicle, kitten)) return true;
        TurnOff();

        if (_leaving != null && ReferenceEquals(_leaving.Vehicle, kitten))
        {
            _leaving.Slide = new ThugLifeSlide(_leaving.Position, KittenGlassesPreset.EndPosition, KittenGlassesPreset.SlideSeconds);
            _on = _leaving;
            _leaving = null;
            LastError = null;
            return true;
        }

        var anchor = KittenGlassesPreset.Anchor(kitten);
        var entry = KittenGlassesPreset.CreateEntry(kitten, anchor,
            KittenGlassesPreset.OffscreenPoint(kitten, anchor, MainCamera()));
        if (!_manager.Add(entry))
        {
            LastError = _manager.LastError ?? $"{_manager.Tag}: sunglasses renderer is unavailable.";
            return false;
        }
        _on = entry;
        LastError = null;
        return true;
    }

    /// <summary>Slides the pair off-screen; the manager removes it when it lands. No-op when off.</summary>
    public void TurnOff()
    {
        Sync();
        if (_on == null) return;
        var exit = KittenGlassesPreset.OffscreenPoint(_on.Vehicle, _on.Part, MainCamera());
        _on.Slide = new ThugLifeSlide(_on.Position, exit, KittenGlassesPreset.SlideSeconds) { RemovesEntry = true };
        if (_leaving != null) _manager.Remove(_leaving);
        _leaving = _on;
        _on = null;
    }

    /// <summary>Removes the pair at once, no slide (unload, world load, the wearer leaving Spiff mode for good).</summary>
    public void Clear()
    {
        if (_on != null) _manager.Remove(_on);
        if (_leaving != null) _manager.Remove(_leaving);
        _on = _leaving = null;
        LastError = null;
    }

    /// <summary>Forgets pairs the manager no longer holds (landed off-screen, cleared) or whose kitten is gone.</summary>
    private void Sync()
    {
        _on = Live(_on);
        _leaving = Live(_leaving);
    }

    private ThugLifeEntry? Live(ThugLifeEntry? entry)
    {
        if (entry == null) return null;
        bool held = false;
        foreach (var e in _manager.Entries)
            if (ReferenceEquals(e, entry)) { held = true; break; }
        if (!held) return null;
        if (!entry.Vehicle.IsDisposed) return entry;
        _manager.Remove(entry);
        return null;
    }

    private static Camera? MainCamera()
    {
        try { return Program.GetMainCamera(); }
        catch { return null; }
    }
}
