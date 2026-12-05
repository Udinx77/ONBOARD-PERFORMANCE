using System.Globalization;
using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

[Collection("db")]
public sealed class ReportExclusionTests : IDisposable
{
    // 2001-09-09 01:46:40 UTC, di luar jam istirahat bawaan.
    private const double T0 = 1_000_000_000;
    private const double Day = 82800;
    private static readonly DateOnly Date = new(2001, 9, 9);

    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;
    private readonly AppConfig _cfg;

    public ReportExclusionTests()
    {
        _cfg = new AppConfig { BaseDir = _dir, DbFile = Path.Combine(_dir, "test.db") };
        File.WriteAllText(Path.Combine(_dir, "machine_map_cache.json"),
            """{"saved_at":0,"rows":[{"OID":"1","Name":"CT0001","R":"192.0.2.1"},{"OID":"2","Name":"CT0002","R":"192.0.2.2"}]}""");
        DatabaseService.InitializeDb(_cfg.DbFile);
        DatabaseService.ApplyExclusions(_cfg, []);
    }

    public void Dispose()
    {
        DatabaseService.ApplyExclusions(_cfg, []);
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private void Scan(double offset, params long[] oids)
    {
        var targets = oids.Select(o => new MachineTarget(o, $"CT000{o}", "R", $"192.0.2.{o}")).ToList();
        var results = targets.ToDictionary(t => t.IpAddress, t => new PingStat(t.IpAddress, 5, 5, 0.0, 10.0));
        DatabaseService.SaveScanResults(_cfg, T0 + offset, T0 + offset, targets, results, []);
    }

    // Unit 2 membalas 60 detik, lalu 60 detik dikecualikan dan tercatat breakdown pada hari itu.
    private void BreakdownAfterOneMinute()
    {
        Scan(0, 1, 2);
        Scan(60, 1, 2);
        DatabaseService.ApplyExclusions(_cfg, [new DelayRow(2, true, null, 165097066, "")]);
        Scan(120, 1, 2);
        DatabaseService.RecordBdDay(_cfg.DbFile, "2001-09-09", [2]);
    }

    private static Dictionary<string, object?> Combined(Dictionary<string, object?> report) =>
        ((Dictionary<string, Dictionary<string, object?>>)report["overall"]!)["combined"];

    private static Dictionary<string, object?> Unit(Dictionary<string, object?> report, string key, long oid) =>
        ((List<Dictionary<string, object?>>)report["units"]!).Single(u => Convert.ToInt64(u[key], CultureInfo.InvariantCulture) == oid);

    private static double Number(object? value) => Convert.ToDouble(value, CultureInfo.InvariantCulture);

    private Dictionary<string, object?> DailyReport() => AvailabilityReportService.BuildReport(_cfg, Date);

    [Fact]
    public void Daily_BreakdownUnitStillCounts()
    {
        BreakdownAfterOneMinute();
        var report = DailyReport();
        var all = Combined(report);

        Assert.Equal(180.0, Number(all["uptime_seconds"]));
        Assert.Equal(2.0, Number(all["target_count"]));
        Assert.Equal(2 * Day - 60, Number(all["expected_seconds"]));
        Assert.Equal(1.0, Number(report["excluded_count"]));
    }

    [Fact]
    public void Daily_FullyExcludedUnit_IsNotATarget()
    {
        DatabaseService.ApplyExclusions(_cfg, [new DelayRow(2, false, null, null, "")]);
        Scan(0, 1, 2);
        Scan(60, 1, 2);
        var report = DailyReport();
        var all = Combined(report);

        Assert.Equal(1.0, Number(all["target_count"]));
        Assert.Equal(2 * Day - 60, Number(all["expected_seconds"]));
        Assert.Null(Unit(report, "machine_oid", 2)["unit_availability_pct"]);
    }

    [Fact]
    public void Daily_UnitWithoutData_RemainsATarget()
    {
        Scan(0, 1);
        Scan(60, 1);
        var all = Combined(DailyReport());

        Assert.Equal(2.0, Number(all["target_count"]));
        Assert.Equal(2 * Day, Number(all["expected_seconds"]));
    }

    [Fact]
    public void Monthly_BreakdownDayStillCounts()
    {
        BreakdownAfterOneMinute();
        var report = MonthlyReportService.BuildMonthlyReport(_cfg, "2001-09");
        var all = Combined(report);

        Assert.Equal(180.0, Number(all["uptime_seconds"]));
        Assert.Equal(30 * Day * 2 - 60, Number(all["expected_seconds"]));
        Assert.Equal(1.0, Number(Unit(report, "oid", 2)["bd_days"]));
    }

}
