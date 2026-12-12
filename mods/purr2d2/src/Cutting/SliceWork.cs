using System.Runtime.ExceptionServices;

namespace Purr2D2.Cutting;

/// <summary>Runs independent geometry items, spreading only work that is worth the hand-off.</summary>
internal static class SliceWork
{
    // Leaves most of the machine to the game's own simulation and render jobs.
    internal static readonly int MaximumWorkers = Math.Clamp(Environment.ProcessorCount / 3, 1, 8);
    private const long TrianglesPerWorker = 1_500;

    /// <summary>Keeps the lowest value offered by any worker.</summary>
    internal static void Lower(ref int lowest, int value)
    {
        for (int seen = Volatile.Read(ref lowest); value < seen;)
        {
            int previous = Interlocked.CompareExchange(ref lowest, value, seen);
            if (previous == seen) return;
            seen = previous;
        }
    }

    internal static void For(int count, long triangles, CancellationToken cancellation, Action<int> body)
    {
        int workers = (int)Math.Min(Math.Min(count, MaximumWorkers), triangles / TrianglesPerWorker);
        if (workers <= 1)
        {
            for (int i = 0; i < count; i++) { cancellation.ThrowIfCancellationRequested(); body(i); }
            return;
        }
        int next = -1;
        try
        {
            // One item at a time: solids differ in size by orders of magnitude.
            Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellation }, _ =>
            {
                for (int i; (i = Interlocked.Increment(ref next)) < count;) { cancellation.ThrowIfCancellationRequested(); body(i); }
            });
        }
        catch (AggregateException error)
        {
            cancellation.ThrowIfCancellationRequested();
            ExceptionDispatchInfo.Throw(error.InnerExceptions[0]);
        }
    }
}
