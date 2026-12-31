namespace UmlautAdaptarr.Services;

public sealed class SearchStatistics(TimeProvider clock)
{
    private const int WindowSeconds = 24 * 60 * 60;
    private readonly long started = clock.GetTimestamp();
    private readonly object gate = new();
    private bool hasEvents;
    // Reuse one slot per elapsed second, independent of the number of releases processed.
    private readonly Bucket[] buckets = new Bucket[WindowSeconds];

    private struct Bucket
    {
        public long Second;
        public long Corrections;
        public long Errors;
    }

    private long ElapsedSeconds => clock.GetElapsedTime(started).Ticks / TimeSpan.TicksPerSecond;

    internal void RecordCorrection() => Record(1, 0);
    internal void RecordError() => Record(0, 1);

    private void Record(int corrections, int errors)
    {
        lock (gate)
        {
            var second = ElapsedSeconds;
            ref var bucket = ref buckets[second % WindowSeconds];
            if (bucket.Second != second)
            {
                bucket = new Bucket { Second = second };
            }
            bucket.Corrections += corrections;
            bucket.Errors += errors;
            hasEvents = true;
        }
    }

    internal (long? Corrections, long? Errors) Last24Hours()
    {
        lock (gate)
        {
            var now = ElapsedSeconds;
            if (!hasEvents && now < WindowSeconds)
            {
                return (null, null);
            }

            long corrections = 0, errors = 0;
            foreach (var bucket in buckets)
            {
                if (bucket.Second > now - WindowSeconds)
                {
                    corrections += bucket.Corrections;
                    errors += bucket.Errors;
                }
            }
            return (corrections, errors);
        }
    }
}
