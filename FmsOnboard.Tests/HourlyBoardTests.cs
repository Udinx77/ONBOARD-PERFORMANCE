using FmsOnboard.Core;
using Microsoft.Data.Sqlite;

namespace FmsOnboard.Tests;

[Collection("db")]
public sealed class HourlyBoardTests : IDisposable
{
    // 2001-09-09 01:46:40 UTC.
    private const double T0 = 1_000_000_000;
    private static readonly DateOnly Day = new(2001, 9, 9);

    private readonly string _dir = Directory.CreateTempSubdirectory("fms-test-").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private AppConfig Config(TimeOnly breakStart, TimeOnly breakEnd)
    {
        var cfg = new AppConfig
        {
            BaseDir = _dir,
            DbFile = Path.Combine(_dir, "test.db"),
            BreakStart = breakStart,
            BreakEnd = breakEnd
        };
        DatabaseService.InitializeDb(cfg.DbFile);
        return cfg;
    }

    private static List<Dictionary<string, object?>> Hours(Dictionary<string, object?> payload) =>
        (List<Dictionary<string, object?>>)payload["hours"]!;

    [Fact]
    public void CountsChecksPerDevice()
    {
        var cfg = Config(new(12, 0), new(13, 0));
        List<MachineTarget> targets =
        [
            new(1, "CT0001", "R", "192.0.2.1"),
            new(2, "CT0002", "R", "192.0.2.2"),
            new(1, "CT0001", "D", "192.0.2.3")
        ];
        var results = targets.ToDictionary(t => t.IpAddress, t => new PingStat(t.IpAddress, 5, 5, 0.0, 10.0));
        DatabaseService.SaveScanResults(cfg, T0, T0, targets, results, []);

        var hour = Hours(DatabaseService.GetHourlyRdpAvailability(cfg, Day))[1];

        Assert.Equal((2L, 1L, 0L), (hour["nR"], hour["nD"], hour["nP"]));
    }

    [Theory]
    [InlineData("12:00", "13:00", new[] { 12 })]
    [InlineData("12:30", "13:30", new int[0])]
    [InlineData("11:30", "14:00", new[] { 12, 13 })]
    public void MarksOnlyFullBreakHours(string start, string end, int[] expected)
    {
        var cfg = Config(TimeOnly.Parse(start), TimeOnly.Parse(end));

        var hours = Hours(DatabaseService.GetHourlyRdpAvailability(cfg, Day));

        Assert.Equal(expected, hours.Where(h => (bool)h["is_break"]!).Select(h => (int)h["hour"]!));
    }

    [Fact]
    public void ReportsTargetAndCurrentHourOnlyForToday()
    {
        var cfg = Config(new(12, 0), new(13, 0));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var past = DatabaseService.GetHourlyRdpAvailability(cfg, Day);
        var now = DatabaseService.GetHourlyRdpAvailability(cfg, today);

        Assert.Equal(98.0, past["target"]);
        Assert.Null(past["current_hour"]);
        Assert.InRange((int)now["current_hour"]!, 0, 23);
    }
}
