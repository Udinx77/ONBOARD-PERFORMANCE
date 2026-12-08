using System.Globalization;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Core;

public static class UnitHistoryService
{
    private static readonly string[] DeviceTypes = ["R", "D", "P"];

    public static Dictionary<string, object?> Build(AppConfig cfg, long oid, DateOnly date, double nowTs)
    {
        double start = DatabaseService.LocalTs(cfg.Timezone, date, TimeOnly.MinValue);
        double end = Math.Min(DatabaseService.LocalTs(cfg.Timezone, date.AddDays(1), TimeOnly.MinValue), nowTs);

        var devices = new Dictionary<string, object?>();
        var samples = new Dictionary<string, List<double?[]>>();
        var rto = new Dictionary<string, List<double?[]>>();
        foreach (var d in DeviceTypes)
        {
            samples[d] = [];
            rto[d] = [];
            devices[d] = new Dictionary<string, object?> { ["samples"] = samples[d], ["rto"] = rto[d] };
        }

        using var conn = DatabaseService.ConnectDb(cfg.DbFile);

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT device_type, checked_at, avg_rtt_ms, packet_loss_pct, excluded
                FROM ping_history
                WHERE machine_oid = $oid AND device_type IN ('R', 'D', 'P')
                  AND checked_at >= $start AND checked_at < $end
                ORDER BY checked_at
                """;
            cmd.Parameters.AddWithValue("$oid", oid);
            cmd.Parameters.AddWithValue("$start", start);
            cmd.Parameters.AddWithValue("$end", end);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                samples[r.GetString(0)].Add([
                    r.GetDouble(1),
                    r.IsDBNull(2) ? null : r.GetDouble(2),
                    r.GetDouble(3),
                    r.GetInt32(4)
                ]);
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT device_type, started_at, ended_at
                FROM downtime_history
                WHERE machine_oid = $oid AND device_type IN ('R', 'D', 'P')
                  AND started_at < $end AND (ended_at IS NULL OR ended_at > $start)
                  AND (COALESCE(ended_at, $now) - started_at) >= $min
                ORDER BY started_at
                """;
            cmd.Parameters.AddWithValue("$oid", oid);
            cmd.Parameters.AddWithValue("$start", start);
            cmd.Parameters.AddWithValue("$end", end);
            cmd.Parameters.AddWithValue("$now", nowTs);
            cmd.Parameters.AddWithValue("$min", cfg.RedAfterMinutes * 60.0);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                rto[r.GetString(0)].Add([r.GetDouble(1), r.IsDBNull(2) ? null : r.GetDouble(2)]);
        }

        return new Dictionary<string, object?>
        {
            ["date"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["start"] = start,
            ["end"] = end,
            ["devices"] = devices
        };
    }
}
