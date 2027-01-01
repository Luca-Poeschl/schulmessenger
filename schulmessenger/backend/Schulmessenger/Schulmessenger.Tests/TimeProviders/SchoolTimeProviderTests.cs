using Schulmessenger.Api.TimeProviders;

namespace Schulmessenger.Tests.TimeProviders;

/// <summary>
/// Unit-Tests für Zeitzonenkonfiguration und Ortszeitberechnung im SchoolTimeProvider.
/// </summary>
public class SchoolTimeProviderTests
{
    [Fact]
    public void LocalTimeZone_ReturnsConfiguredTimeZone()
    {
        // Arrange
        var customTimeZone = TimeZoneInfo.CreateCustomTimeZone(
            "TestPlusTwo",
            TimeSpan.FromHours(2),
            "UTC+2",
            "UTC+2");

        // Act
        var customProvider = new SchoolTimeProvider(customTimeZone);
        var utcProvider = new SchoolTimeProvider(TimeZoneInfo.Utc);

        // Assert
        Assert.Equal(customTimeZone, customProvider.LocalTimeZone);
        Assert.Equal(TimeZoneInfo.Utc, utcProvider.LocalTimeZone);
    }

    [Fact]
    public void GetLocalNow_ConvertsUtcNowUsingConfiguredTimeZone()
    {
        // Arrange
        var customTimeZone = TimeZoneInfo.CreateCustomTimeZone(
            "TestPlusThree",
            TimeSpan.FromHours(3),
            "UTC+3",
            "UTC+3");
        var provider = new SchoolTimeProvider(customTimeZone);

        // Act
        var localNow = provider.GetLocalNow();

        // Assert
        Assert.Equal(TimeSpan.FromHours(3), localNow.Offset);
        Assert.Equal(customTimeZone.GetUtcOffset(provider.GetUtcNow()), localNow.Offset);
    }
}