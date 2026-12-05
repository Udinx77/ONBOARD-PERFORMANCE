using FmsOnboard.Core;

namespace FmsOnboard.Tests;

public class DeviceStatusDisplayTests
{
    [Theory]
    [InlineData("Green", 5, "Reply")]
    [InlineData("Yellow", 5, "Intermittent")]
    [InlineData("Orange", 5, "Putus < 5 menit")]
    [InlineData("Orange", 7, "Putus < 7 menit")]
    [InlineData("Red", 5, "RTO")]
    [InlineData("N/A", 5, "N/A")]
    [InlineData(null, 5, "N/A")]
    public void Label_MapsStoredStatus(string? status, int minutes, string expected) =>
        Assert.Equal(expected, DeviceStatusDisplay.Label(status, minutes));

    [Theory]
    [InlineData("Red", 1000.0, 1300.0, 300.0)]
    [InlineData("Orange", 1000.0, 1060.0, null)]
    [InlineData("Red", null, 1300.0, null)]
    [InlineData("Red", 1400.0, 1300.0, null)]
    public void RtoSeconds_OnlyForRedWithValidStart(string status, double? failSince, double lastChecked, double? expected) =>
        Assert.Equal(expected, DeviceStatusDisplay.RtoSeconds(status, failSince, lastChecked));
}
