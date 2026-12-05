using System.Globalization;
using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

[Collection("db")]
public sealed class ExclusionTests : IDisposable
{
    // 2001-09-09 01:46:40 UTC, di luar jam istirahat bawaan.
    private const double T0 = 1_000_000_000;
    private static readonly DateOnly Day = new(2001, 9, 9);

    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;
    private readonly AppConfig _cfg;

    public ExclusionTests()
    {
        _cfg = new AppConfig { BaseDir = _dir, DbFile = Path.Combine(_dir, "test.db") };
        DatabaseService.InitializeDb(_cfg.DbFile);
    }

    public void Dispose()
    {
        DatabaseService.ApplyExclusions(_cfg, []);
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private static DelayRow Queued(long oid) => new(oid, true, null, null, "Antri");

    private void Scan(double offset, params long[] oids)
    {
        var targets = oids.Select(o => new MachineTarget(o, $"CT000{o}", "R", $"192.0.2.{o}")).ToList();
        var results = targets.ToDictionary(t => t.IpAddress, t => new PingStat(t.IpAddress, 5, 5, 0.0, 10.0));
        DatabaseService.SaveScanResults(_cfg, T0 + offset, T0 + offset, targets, results, []);
    }

    private object? Scalar(string sql)
    {
        using var conn = DatabaseService.ConnectDb(_cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    private double Sum(string column) =>
        Convert.ToDouble(Scalar($"SELECT TOTAL({column}) FROM availability_daily"), CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(165096025L, null, null, true)]
    [InlineData(165096022L, null, null, true)]
    [InlineData(null, 165097066L, null, true)]
    [InlineData(null, 165097069L, null, true)]
    [InlineData(null, null, "IDWP shift", true)]
    [InlineData(null, null, "Breakdown engine", true)]
    [InlineData(null, null, "Antri", false)]
    [InlineData(1L, 2L, "Refueling", false)]
    [InlineData(null, null, null, false)]
    public void IsBreakdown_OnlyRealBreakdowns(long? category, long? delayClass, string? name, bool expected) =>
        Assert.Equal(expected, DatabaseService.IsBreakdown(category, delayClass, name));

    [Fact]
    public void InitializeDb_AddsColumnsToOldDatabase()
    {
        var old = Path.Combine(_dir, "old.db");
        using (var conn = DatabaseService.ConnectDb(old))
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE ping_history (
                    id INTEGER PRIMARY KEY AUTOINCREMENT, scan_id INTEGER NOT NULL, checked_at REAL NOT NULL,
                    machine_oid INTEGER NOT NULL, machine_name TEXT, device_type TEXT NOT NULL, ip_address TEXT NOT NULL,
                    packets_sent INTEGER NOT NULL, packets_received INTEGER NOT NULL, packet_loss_pct REAL NOT NULL,
                    avg_rtt_ms REAL, min_rtt_ms REAL, max_rtt_ms REAL, jitter_ms REAL, is_available INTEGER NOT NULL);
                CREATE TABLE availability_daily (
                    machine_oid INTEGER NOT NULL, machine_name TEXT, device_type TEXT NOT NULL, ip_address TEXT NOT NULL,
                    local_date TEXT NOT NULL, uptime_seconds REAL NOT NULL DEFAULT 0,
                    downtime_seconds REAL NOT NULL DEFAULT 0, observed_seconds REAL NOT NULL DEFAULT 0,
                    PRIMARY KEY(machine_oid, device_type, ip_address, local_date));
                """;
            cmd.ExecuteNonQuery();
        }

        DatabaseService.InitializeDb(old);
        DatabaseService.InitializeDb(old);

        using var check = DatabaseService.ConnectDb(old);
        using var q = check.CreateCommand();
        q.CommandText = """
            SELECT (SELECT COUNT(*) FROM pragma_table_info('ping_history') WHERE name = 'excluded'),
                   (SELECT COUNT(*) FROM pragma_table_info('availability_daily') WHERE name = 'excluded_seconds')
            """;
        using var rdr = q.ExecuteReader();
        rdr.Read();
        Assert.Equal((1L, 1L), (rdr.GetInt64(0), rdr.GetInt64(1)));
    }

    [Fact]
    public void ExcludedInterval_IsStoredApart()
    {
        DatabaseService.ApplyExclusions(_cfg, [Queued(1)]);
        Scan(0, 1);
        Scan(60, 1);
        Assert.Equal((0.0, 0.0, 60.0), (Sum("uptime_seconds"), Sum("observed_seconds"), Sum("excluded_seconds")));
    }

    [Fact]
    public void ApplyExclusions_RecordsOnlyBreakdown_AndNeverDeletes()
    {
        DatabaseService.ApplyExclusions(_cfg, [Queued(1), new DelayRow(2, true, null, 165097066, "")]);
        DatabaseService.ApplyExclusions(_cfg, []);

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal([2L], DatabaseService.GetBdDays(_cfg.DbFile, today, today).Select(x => x.Oid));
    }

    [Fact]
    public void StaleExclusions_ExpireOnNextScan()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        DatabaseService.ApplyExclusions(_cfg, [Queued(1)], now - 301);
        Scan(0, 1);
        Scan(60, 1);
        Assert.Equal((60.0, 0.0), (Sum("uptime_seconds"), Sum("excluded_seconds")));
    }

    [Fact]
    public void HourlyChart_SkipsOnlyExcludedSamples()
    {
        DatabaseService.ApplyExclusions(_cfg, [Queued(2)]);
        Scan(0, 1, 2);
        DatabaseService.ApplyExclusions(_cfg, []);
        Scan(60, 1, 2);

        var hours = (List<Dictionary<string, object?>>)DatabaseService.GetHourlyRdpAvailability(_cfg, Day)["hours"]!;
        Assert.Equal(3L, hours[1]["samples"]);
    }
}
