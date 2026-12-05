using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

[Collection("db")]
public sealed class DeviceStatusRuleTests : IDisposable
{
    // 2001-09-09 01:46:40 UTC, di luar jam istirahat bawaan.
    private const double T0 = 1_000_000_000;
    private const string Ip = "192.0.2.1";

    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;
    private readonly AppConfig _cfg;

    public DeviceStatusRuleTests()
    {
        _cfg = new AppConfig { BaseDir = _dir, DbFile = Path.Combine(_dir, "test.db") };
        DatabaseService.InitializeDb(_cfg.DbFile);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private void Scan(double offset, int received, int sent = 5)
    {
        var targets = new List<MachineTarget> { new(1, "CT0001", "R", Ip) };
        var loss = (sent - received) / (double)sent * 100.0;
        var results = new Dictionary<string, PingStat>
        {
            [Ip] = new(Ip, sent, received, loss, received > 0 ? 10.0 : null)
        };
        DatabaseService.SaveScanResults(_cfg, T0 + offset, T0 + offset, targets, results, []);
    }

    private DeviceStatusRow Row() => DatabaseService.GetLatestStatusMap(_cfg.DbFile)[(1L, "R", Ip)];

    private (double Up, double Down) Totals()
    {
        using var conn = DatabaseService.ConnectDb(_cfg.DbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT SUM(uptime_seconds), SUM(downtime_seconds) FROM availability_daily";
        using var rdr = cmd.ExecuteReader();
        rdr.Read();
        return (rdr.GetDouble(0), rdr.GetDouble(1));
    }

    [Fact]
    public void FiveOfFive_IsGreenAndAvailable()
    {
        Scan(0, 5);
        Assert.Equal("Green", Row().Status);
        Assert.True(Row().IsAvailable);
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(1, 5)]
    [InlineData(1, 10)]
    public void PartialReply_IsYellowAndAvailable(int received, int sent)
    {
        Scan(0, received, sent);
        Assert.Equal("Yellow", Row().Status);
        Assert.True(Row().IsAvailable);
    }

    [Fact]
    public void FirstScanWithNoReply_IsOrangeAndUnavailable()
    {
        Scan(0, 0);
        Assert.Equal("Orange", Row().Status);
        Assert.False(Row().IsAvailable);
    }

    [Fact]
    public void NoReply_TurnsRedAtFiveMinutes()
    {
        for (var t = 0; t <= 240; t += 60) Scan(t, 0);
        Assert.Equal("Orange", Row().Status);
        Scan(300, 0);
        Assert.Equal("Red", Row().Status);
    }

    [Fact]
    public void ReplyAfterRed_ClearsFailSince()
    {
        for (var t = 0; t <= 300; t += 60) Scan(t, 0);
        Assert.Equal("Red", Row().Status);
        Scan(360, 1);
        Assert.Equal("Yellow", Row().Status);
        Assert.Null(Row().FailSince);
    }

    [Fact]
    public void DowntimeStartsAtFirstFailedScan()
    {
        Scan(0, 5);
        Scan(60, 0);
        Scan(120, 0);
        Assert.Equal((60.0, 60.0), Totals());
    }

    [Fact]
    public void GapLongerThanLimit_RestartsOutageTimer()
    {
        Scan(0, 0);
        Scan(60, 0);
        Scan(660, 0);
        Assert.Equal("Orange", Row().Status);
        Assert.Equal(T0 + 660, Row().FailSince);
        for (var t = 720; t <= 900; t += 60) Scan(t, 0);
        Assert.Equal("Orange", Row().Status);
        Scan(960, 0);
        Assert.Equal("Red", Row().Status);
    }

    [Fact]
    public void FromEnv_UsesNewDefaults_AndEnvStillWins()
    {
        const string loss = "FAILURE_LOSS_THRESHOLD_PERCENT";
        const string red = "RED_AFTER_MINUTES";
        var oldLoss = Environment.GetEnvironmentVariable(loss);
        var oldRed = Environment.GetEnvironmentVariable(red);
        try
        {
            Environment.SetEnvironmentVariable(loss, null);
            Environment.SetEnvironmentVariable(red, null);
            Assert.Equal(99.0, AppConfig.FromEnv().FailureLossThresholdPercent);
            Assert.Equal(5, AppConfig.FromEnv().RedAfterMinutes);

            Environment.SetEnvironmentVariable(loss, "40");
            Environment.SetEnvironmentVariable(red, "15");
            Assert.Equal(40.0, AppConfig.FromEnv().FailureLossThresholdPercent);
            Assert.Equal(15, AppConfig.FromEnv().RedAfterMinutes);
        }
        finally
        {
            Environment.SetEnvironmentVariable(loss, oldLoss);
            Environment.SetEnvironmentVariable(red, oldRed);
        }
    }
}
