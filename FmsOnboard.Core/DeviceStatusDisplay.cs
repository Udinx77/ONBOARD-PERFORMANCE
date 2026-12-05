namespace FmsOnboard.Core;

public static class DeviceStatusDisplay
{
    public static string Label(string? status, int redAfterMinutes) => status switch
    {
        "Green" => "Reply",
        "Yellow" => "Intermittent",
        "Orange" => $"Putus < {redAfterMinutes} menit",
        "Red" => "RTO",
        _ => status ?? "N/A"
    };

    // Dihitung sampai cek terakhir, supaya durasi tidak terus bertambah saat collector mati.
    public static double? RtoSeconds(string? status, double? failSince, double lastCheckedAt) =>
        status == "Red" && failSince is double since && since <= lastCheckedAt ? lastCheckedAt - since : null;
}
