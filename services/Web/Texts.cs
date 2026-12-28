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

    public static string Type(string type) => type == "return" ? "Retur" : "Sending";

    public static string Weight(decimal kilos) => $"{kilos:0.###} kg".Replace('.', ',');

    public static string FailureReason(string? reason) => reason switch
    {
        "OUTSIDE_DELIVERY_AREA" => "En av adressene er utenfor området vi leverer i.",
        "OVER_WEIGHT_LIMIT" => "Pakken er for tung.",
        _ => "Vi kan ikke ta med denne pakken.",
    };

    public static string Price(int minor) => $"{minor / 100} kr";

    // UTC, because the runtime image has no time zone data.
    public static string Time(DateTime utc) => $"{utc:dd.MM.yyyy HH:mm} UTC";
}
