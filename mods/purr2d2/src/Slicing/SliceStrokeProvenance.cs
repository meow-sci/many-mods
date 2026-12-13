using System.Runtime.CompilerServices;

namespace Purr2D2.Slicing;

/// <summary>Which stroke made a fragment. That stroke may not cut it again; every later one may.</summary>
internal sealed class SliceStrokeProvenance<T> where T : class
{
    private ConditionalWeakTable<T, StrongBox<ulong>> _made = [];
    internal void Mark(T identity, ulong stroke) => _made.AddOrUpdate(identity, new(stroke));
    internal ulong? MadeIn(T identity) => _made.TryGetValue(identity, out var stroke) ? stroke.Value : null;
    internal bool Suppress(T identity, ulong stroke) => MadeIn(identity) is { } made && stroke <= made;
    internal void Clear() => _made = [];
}
