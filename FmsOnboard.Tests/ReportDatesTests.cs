using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

[Collection("db")]
public sealed class ReportDatesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;
    private readonly AppConfig _cfg;

    public ReportDatesTests()
    {
        _cfg = new AppConfig { BaseDir = _dir, DbFile = Path.Combine(_dir, "test.db") };
        DatabaseService.InitializeDb(_cfg.DbFile);
        DatabaseService.ApplyExclusions(_cfg, []);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private void AddDay(string localDate)
    {
        using var conn = DatabaseService.ConnectDb(_cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO availability_daily (machine_oid, device_type, ip_address, local_date, uptime_seconds, observed_seconds)
            VALUES (1, 'R', '192.0.2.1', $d, 60, 60)
            """;
        cmd.Parameters.AddWithValue("$d", localDate);
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Dates_ReturnsEveryStoredDayUpToLimit()
    {
        AddDay("2001-09-09");
        AddDay("2001-09-10");
        AddDay("2001-09-12");

        var dates = DatabaseService.GetAvailabilityDates(_cfg.DbFile, new DateOnly(2001, 9, 11));

        Assert.Equal([new DateOnly(2001, 9, 9), new DateOnly(2001, 9, 10)], dates);
    }

    [Fact]
    public void Dates_EmptyDatabase_ReturnsEmpty() =>
        Assert.Empty(DatabaseService.GetAvailabilityDates(_cfg.DbFile, new DateOnly(2001, 9, 11)));

    [Fact]
    public void BuildReport_UsesGivenMachineMap()
    {
        var map = new Dictionary<long, MachineInfo> { [1] = new MachineInfo { Name = "CT0001", R = "192.0.2.1" } };

        var report = AvailabilityReportService.BuildReport(_cfg, new DateOnly(2001, 9, 9), map);

        Assert.Equal(1, Convert.ToInt32(report["unit_count"]));
    }
}
