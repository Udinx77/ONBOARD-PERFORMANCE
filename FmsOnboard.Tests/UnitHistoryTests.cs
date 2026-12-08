using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

[Collection("db")]
public sealed class UnitHistoryTests : IDisposable
{
    private static readonly DateOnly Day = new(2001, 9, 9);
    private static readonly double T0 = DatabaseService.LocalTs(TimeZoneInfo.Utc, Day, TimeOnly.MinValue);

    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private AppConfig Config(int redAfterMinutes = 5)
    {
        var cfg = new AppConfig
        {
            BaseDir = _dir,
            DbFile = Path.Combine(_dir, "test.db"),
            Timezone = TimeZoneInfo.Utc,
            RedAfterMinutes = redAfterMinutes
        };
        DatabaseService.InitializeDb(cfg.DbFile);
        using var conn = DatabaseService.ConnectDb(cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO scan_runs (id, started_at, scan_status) VALUES (1, 0, 'SUCCESS')";
        cmd.ExecuteNonQuery();
        return cfg;
    }

    private static void AddSample(AppConfig cfg, long oid, string device, double at, double? rtt, double loss, int excluded)
    {
        using var conn = DatabaseService.ConnectDb(cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ping_history
            (scan_id, checked_at, machine_oid, device_type, ip_address, packets_sent, packets_received,
             packet_loss_pct, avg_rtt_ms, is_available, excluded)
            VALUES (1, $at, $oid, $dev, '192.0.2.1', 5, 5, $loss, $rtt, 1, $ex)
            """;
        cmd.Parameters.AddWithValue("$at", at);
        cmd.Parameters.AddWithValue("$oid", oid);
        cmd.Parameters.AddWithValue("$dev", device);
        cmd.Parameters.AddWithValue("$loss", loss);
        cmd.Parameters.AddWithValue("$rtt", (object?)rtt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ex", excluded);
        cmd.ExecuteNonQuery();
    }

    private static void AddOutage(AppConfig cfg, long oid, string device, double start, double? end)
    {
        using var conn = DatabaseService.ConnectDb(cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO downtime_history
            (machine_oid, device_type, ip_address, started_at, ended_at, duration_seconds, created_at)
            VALUES ($oid, $dev, '192.0.2.1', $s, $e, $d, $s)
            """;
        cmd.Parameters.AddWithValue("$oid", oid);
        cmd.Parameters.AddWithValue("$dev", device);
        cmd.Parameters.AddWithValue("$s", start);
        cmd.Parameters.AddWithValue("$e", (object?)end ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$d", end.HasValue ? end.Value - start : DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static Dictionary<string, object?> Device(Dictionary<string, object?> payload, string key) =>
        (Dictionary<string, object?>)((Dictionary<string, object?>)payload["devices"]!)[key]!;

    private static List<double?[]> Samples(Dictionary<string, object?> payload, string key) =>
        (List<double?[]>)Device(payload, key)["samples"]!;

    private static List<double?[]> Rto(Dictionary<string, object?> payload, string key) =>
        (List<double?[]>)Device(payload, key)["rto"]!;

    [Fact]
    public void ReturnsOnlyThisUnitsSamplesForTheDay()
    {
        var cfg = Config();
        AddSample(cfg, 1, "R", T0 + 60, 20, 0, 0);
        AddSample(cfg, 1, "R", T0 + 120, null, 100, 1);
        AddSample(cfg, 1, "R", T0 - 60, 20, 0, 0);
        AddSample(cfg, 2, "R", T0 + 60, 20, 0, 0);

        var payload = UnitHistoryService.Build(cfg, 1, Day, T0 + 3600);

        Assert.Equal(
            [new double?[] { T0 + 60, 20, 0, 0 }, new double?[] { T0 + 120, null, 100, 1 }],
            Samples(payload, "R"));
        Assert.Empty(Samples(payload, "D"));
        Assert.Empty(Samples(payload, "P"));
    }

    [Fact]
    public void KeepsOnlyOutagesOfRedAfterMinutesOrMore()
    {
        var cfg = Config(redAfterMinutes: 5);
        AddOutage(cfg, 1, "R", T0 + 100, T0 + 399);
        AddOutage(cfg, 1, "R", T0 + 1000, T0 + 1300);

        var payload = UnitHistoryService.Build(cfg, 1, Day, T0 + 3600);

        Assert.Equal([new double?[] { T0 + 1000, T0 + 1300 }], Rto(payload, "R"));
    }

    [Fact]
    public void IncludesOpenAndCrossMidnightOutages()
    {
        var cfg = Config();
        AddOutage(cfg, 1, "R", T0 - 600, T0 + 600);
        AddOutage(cfg, 1, "R", T0 + 5000, null);

        var payload = UnitHistoryService.Build(cfg, 1, Day, T0 + 5400);

        Assert.Equal(
            [new double?[] { T0 - 600, T0 + 600 }, new double?[] { T0 + 5000, null }],
            Rto(payload, "R"));
    }

    [Fact]
    public void DropsOpenOutageShorterThanRedAfterMinutes()
    {
        var cfg = Config();
        AddOutage(cfg, 1, "R", T0 + 5000, null);

        var payload = UnitHistoryService.Build(cfg, 1, Day, T0 + 5100);

        Assert.Empty(Rto(payload, "R"));
    }

    [Theory]
    [InlineData(3600, 3600)]
    [InlineData(200000, 86400)]
    public void EndIsNowForTodayAndMidnightForPastDays(double nowOffset, double endOffset)
    {
        var cfg = Config();

        var payload = UnitHistoryService.Build(cfg, 1, Day, T0 + nowOffset);

        Assert.Equal(T0, payload["start"]);
        Assert.Equal(T0 + endOffset, payload["end"]);
        Assert.Equal("2001-09-09", payload["date"]);
    }

    [Fact]
    public void UnknownUnitReturnsEmptyDevices()
    {
        var cfg = Config();

        var payload = UnitHistoryService.Build(cfg, 999, Day, T0 + 3600);

        foreach (var key in new[] { "R", "D", "P" })
        {
            Assert.Empty(Samples(payload, key));
            Assert.Empty(Rto(payload, key));
        }
    }
}
