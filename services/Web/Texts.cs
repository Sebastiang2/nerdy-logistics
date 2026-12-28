namespace NerdyLogistics.Web;

/// <summary>Norwegian texts for the codes the services use.</summary>
public static class Texts
{
    public static string Status(string status) => status switch
    {
        "ShipmentProcessed" => "Pakken er registrert",
        "TrackingStarted" => "Sporingen er startet",
        _ => status,
    };

    // UTC, because the runtime image has no time zone data.
    public static string Time(DateTime utc) => $"{utc:dd.MM.yyyy HH:mm} UTC";
}
