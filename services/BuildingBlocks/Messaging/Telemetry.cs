using System.Diagnostics;

namespace NerdyLogistics.BuildingBlocks.Messaging;

public static class Telemetry
{
    public const string SourceName = "NerdyLogistics.Messaging";
    public const string TraceParentHeader = "traceparent";
    private static readonly ActivitySource Source = new(SourceName);

    /// <summary>Continues the trace carried by a W3C traceparent, or starts a new one when it is missing or malformed.</summary>
    public static Activity? Start(string name, ActivityKind kind, string? traceParent)
    {
        ActivityContext.TryParse(traceParent, null, isRemote: true, out var parent);
        return Source.StartActivity(name, kind, parent);
    }
}
