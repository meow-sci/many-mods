namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The nearest few of many candidates, kept sorted by distance as they come (insertion into a fixed array).
/// When full, a candidate further than the furthest kept is dropped, and a nearer one pushes the furthest out.
/// No allocation after construction; game-free so the ranking is tested headless.
/// </summary>
internal sealed class NearestList(int capacity)
{
    private readonly float[] _distance = new float[capacity];
    private readonly int[] _item = new int[capacity];

    public int Count { get; private set; }

    public int Capacity => _item.Length;

    /// <summary>Candidates offered since <see cref="Clear"/>, kept or not.</summary>
    public int Offered { get; private set; }

    public float DistanceAt(int i) => _distance[i];

    public int ItemAt(int i) => _item[i];

    public void Clear()
    {
        Count = 0;
        Offered = 0;
    }

    /// <summary>
    /// Offers a candidate; false when it was dropped because the list is full of nearer ones.
    /// <paramref name="released"/> is the item that no longer has a place (the offered one when dropped, the furthest
    /// kept one when pushed out), or -1, so the caller can reuse its storage.
    /// </summary>
    public bool Offer(float distance, int item, out int released)
    {
        Offered++;
        released = -1;
        if (!(distance >= float.MinValue)) distance = float.MaxValue; // NaN ranks last
        int count = Count;
        if (count == _item.Length)
        {
            if (distance >= _distance[count - 1])
            {
                released = item;
                return false;
            }
            count--;
            released = _item[count];
        }
        int i = count;
        while (i > 0 && _distance[i - 1] > distance)
        {
            _distance[i] = _distance[i - 1];
            _item[i] = _item[i - 1];
            i--;
        }
        _distance[i] = distance;
        _item[i] = item;
        Count = count + 1;
        return true;
    }
}
