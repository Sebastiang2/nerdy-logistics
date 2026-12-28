using System.ComponentModel.DataAnnotations;

namespace NerdyLogistics.BuildingBlocks.Messaging;

public sealed class MessagingOptions
{
    [Required] public string Uri { get; set; } = "";

    /// <summary>Replaces the password in Uri. Kubernetes supplies it as the file Messaging__Password (ConnectionSettings).</summary>
    public string? Password { get; set; }

    /// <summary>Total tries before a failing message is dead-lettered.</summary>
    [Range(1, 20)] public int MaxAttempts { get; set; } = 5;

    /// <summary>Part of the retry queue definition. Delete the retry queues before changing it on a live broker.</summary>
    [Range(1, 600_000)] public int RetryDelayMs { get; set; } = 2000;

    [Range(10, 60_000)] public int OutboxPollMs { get; set; } = 200;
}

public sealed record ServiceInfo(string Name);
