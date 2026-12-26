using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Session;

// Fixed 1001 buckets, 8008 bytes of counts per stage. Single frame-loop owner;
// no raw samples, tasks or per-frame allocations. Invalid samples are counted.
internal sealed class VideoLatencyHistogram
{
    private readonly long[] _buckets = new long[1001];
    private double _sum;
    public long SampleCount { get; private set; }
    public long MissingSamples { get; private set; }
    public long RejectedSamples { get; private set; }
    public double? Mean => SampleCount == 0 ? null : _sum / SampleCount;

    public void Record(double? milliseconds)
    {
        if (milliseconds is not double value) { MissingSamples++; return; }
        if (!double.IsFinite(value) || value is < 0 or > 5000) { RejectedSamples++; return; }
        _buckets[(int)Math.Ceiling(value / 5)]++;
        _sum += value;
        SampleCount++;
    }

    public VideoLatencyDistribution Snapshot()
    {
        if (SampleCount == 0) { return new(0, MissingSamples, RejectedSamples, null, null, null); }
        int bucket = 0;
        long cumulative = _buckets[0];
        double p95 = AdvanceTo(0.95);
        double p99 = AdvanceTo(0.99);
        return new(SampleCount, MissingSamples, RejectedSamples, Mean, p95, p99);

        double AdvanceTo(double fraction)
        {
            long target = (long)Math.Ceiling(SampleCount * fraction);
            while (cumulative < target && bucket < _buckets.Length - 1) { cumulative += _buckets[++bucket]; }
            return bucket * 5d;
        }
    }
}
