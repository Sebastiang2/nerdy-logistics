using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace NerdyLogistics.Tests;

/// <summary>One exported measurement series. Buckets holds how many values were at or below each boundary.</summary>
public sealed record Series(string Name, IReadOnlyDictionary<string, string> Tags, long Count, double Sum, double Gauge, IReadOnlyDictionary<double, long> Buckets);

/// <summary>Receives what a service would send to the monitoring system, at the moment a test asks for it.</summary>
public sealed class Metrics
{
    private readonly Exporter _exporter = new();
    private BaseExportingMetricReader? _reader;

    /// <summary>A service that is started again gets a new reader, because a reader belongs to one service.</summary>
    public void AddTo(MeterProviderBuilder meters) => meters.AddReader(_reader = new BaseExportingMetricReader(_exporter));

    public IReadOnlyList<Series> Read(string name)
    {
        lock (_exporter)
        {
            _exporter.Received.Clear();
            _reader!.Collect();
            return [.. _exporter.Received.Where(s => s.Name == name)];
        }
    }

    private sealed class Exporter : BaseExporter<Metric>
    {
        public List<Series> Received { get; } = [];

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    var tags = new Dictionary<string, string>();
                    foreach (var tag in point.Tags) tags[tag.Key] = $"{tag.Value}";
                    var isHistogram = metric.MetricType == MetricType.Histogram;
                    var buckets = new Dictionary<double, long>();
                    long total = 0;
                    if (isHistogram)
                        foreach (var bucket in point.GetHistogramBuckets())
                            buckets[bucket.ExplicitBound] = total += bucket.BucketCount;
                    Received.Add(new Series(metric.Name, tags,
                        isHistogram ? point.GetHistogramCount() : 0,
                        isHistogram ? point.GetHistogramSum() : 0,
                        metric.MetricType == MetricType.DoubleGauge ? point.GetGaugeLastValueDouble() : 0, buckets));
                }
            return ExportResult.Success;
        }
    }
}
