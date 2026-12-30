using static MeowSci.RadialMenu.RadialLayout;

namespace MeowSci.RadialMenu;

public enum RadialResult { KeepOpen, Close, RootHub }

public sealed record RadialPage<T>(string Title, IReadOnlyList<T> Items);

/// <summary>One open menu. The caller owns the items and decides when to discard the menu.</summary>
public sealed class RadialMenu<T>
{
    private readonly Stack<(RadialPage<T> Page, T Item)> _parents = new();
    internal string WindowId { get; }
    internal (float X, float Y)? Anchor { get; set; }
    public int Frames { get; internal set; }
    private RadialPage<T> _page;
    /// <summary>Multiplier on the fitted wheel size. Values above one still respect the viewport.</summary>
    public float Scale { get; init; } = 1;
    /// <summary>Multiplier on the normal fitted font sizes, independent of the wheel geometry.</summary>
    public float TextScale { get; init; } = 1;
    public string HubLabel { get; init; } = "Close";
    public string BackLabel { get; init; } = "< Back";
    public Func<T, RadialPage<T>?>? Submenu { get; init; }
    public string? Message { get; set; }
    public string Title => _page.Title;
    public IReadOnlyList<T> Items => _page.Items;
    public int Count => Items.Count;
    public int Depth => _parents.Count;
    public IEnumerable<T> Path => _parents.Reverse().Select(p => p.Item);

    public RadialMenu(string id, RadialPage<T> root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        WindowId = "##RadialMenu-" + id;
        _page = Validate(root);
    }

    public (float Wheel, float Text) Fit(float fontSize, float width, float height) =>
        (FitScale(fontSize, width, height, Scale), FitScale(fontSize, width, height, TextScale));

    private static RadialPage<T> Validate(RadialPage<T> page)
    {
        if (page.Items.Count is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(page), "A radial page needs 1 to 12 items.");
        return page;
    }

    // Resolve clicks before drawing. Non-pointer input can use exactly the same navigation.
    public RadialResult Select(int slot, Func<int, T, RadialResult> activate, bool rightClick = false)
    {
        Message = null;
        if (rightClick || slot == Hub)
        {
            if (!_parents.TryPop(out var parent))
                return rightClick ? RadialResult.Close : RadialResult.RootHub;
            _page = parent.Page;
            return RadialResult.KeepOpen;
        }
        if (slot < 0 || slot >= Count) return RadialResult.Close;
        var item = _page.Items[slot];
        if (Submenu?.Invoke(item) is not { } child) return activate(slot, item);
        Validate(child);
        _parents.Push((_page, item));
        _page = child;
        return RadialResult.KeepOpen;
    }
}
