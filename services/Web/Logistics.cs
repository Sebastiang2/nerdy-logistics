using System.Net;
using System.Text.RegularExpressions;

namespace NerdyLogistics.Web;

public sealed record ParcelEvent(string Status, DateTime OccurredAt);

/// <summary>What the page may show about a parcel to anyone who has its consignment number (D-31).</summary>
public sealed record TrackedParcel(string ConsignmentNumber, string Status, IReadOnlyList<ParcelEvent> History);

/// <summary>The customer page's calls to the four services. They stay private: only this page is public (D-30).</summary>
public sealed partial class Logistics(IHttpClientFactory clients)
{
    public static readonly string[] Services = ["payment", "booking", "shipment", "tracking"];

    /// <summary>Cleans up what a customer typed. Null when it cannot be a consignment number.</summary>
    public static string? ParseConsignmentNumber(string value)
    {
        var number = value.Replace(" ", "").ToUpperInvariant();
        return ConsignmentNumber().IsMatch(number) ? number : null;
    }

    public Task<TrackedParcel?> TrackAsync(string consignmentNumber, CancellationToken ct) =>
        GetAsync<TrackedParcel>("tracking", $"/tracking/{consignmentNumber}", ct);

    private async Task<T?> GetAsync<T>(string service, string path, CancellationToken ct) where T : class
    {
        using var response = await clients.CreateClient(service).GetAsync(path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct);
    }

    [GeneratedRegex(@"\ANL[0-9]{12}\z")]
    private static partial Regex ConsignmentNumber();
}
