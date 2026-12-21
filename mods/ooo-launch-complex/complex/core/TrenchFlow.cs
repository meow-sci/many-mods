using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

public readonly record struct TrenchFlowSample(float Strength, float X, float Y);

/// <summary>A short regular history of impinging exhaust. The flow takes time to reach each section of the
/// trench, both while starting and after shutdown. The ring is fixed-size regardless of warp or engine count.</summary>
public sealed class TrenchFlow
{
    public const float TravelSpeed = 85f;
    private const int HistoryCount = 96;
    private const float HistoryStep = .05f;
    private readonly TrenchFlowSample[] _history = new TrenchFlowSample[HistoryCount];
    private TrenchFlowSample _latest;
    private int _head;
    private float _rest;

    public void Advance(float delta, TrenchFlowSample source)
    {
        if (!(delta > 0) || !float.IsFinite(delta)) return;
        _latest = source;
        _rest += delta;
        if (_rest >= HistoryStep * HistoryCount)
        {
            Array.Fill(_history, source);
            _rest %= HistoryStep;
            return;
        }
        while (_rest >= HistoryStep)
        {
            _rest -= HistoryStep;
            _head = (_head + 1) % HistoryCount;
            _history[_head] = source;
        }
    }

    public TrenchFlowSample AtDistance(float distance)
    {
        float seconds = distance / TravelSpeed;
        if (seconds < HistoryStep) return _latest;
        int ago = Math.Clamp((int)Math.Ceiling((seconds - _rest) / HistoryStep), 0, HistoryCount - 1);
        return _history[(_head + HistoryCount - ago) % HistoryCount];
    }

    public void Clear()
    {
        Array.Clear(_history);
        _latest = default;
        _rest = 0;
        _head = 0;
    }
}
