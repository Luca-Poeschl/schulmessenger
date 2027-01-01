using Schulmessenger.Api.Helpers;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Helpers;

/// <summary>
/// Unit-Tests für die Zeitberechnung bis zur nächsten geplanten Ausführung im BackgroundScheduleHelper.
/// </summary>
public class BackgroundScheduleHelperTests
{
    private static TimeZoneInfo GetBerlinOrCentralEuropeanTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        }
    }

    [Theory]
    [InlineData(2, 30, 0, 3, 45, 1, 15, 0)]
    [InlineData(3, 44, 30, 3, 45, 0, 0, 30)]
    [InlineData(3, 45, 0, 3, 45, 24, 0, 0)]
    [InlineData(4, 0, 0, 4, 0, 24, 0, 0)]
    [InlineData(5, 15, 0, 3, 45, 22, 30, 0)]
    public void GetDelayUntilNextRun_VariousUtcTimes_ReturnsExpectedDelay(
        int currentHour,
        int currentMinute,
        int currentSecond,
        int scheduledHour,
        int scheduledMinute,
        int expectedDelayHours,
        int expectedDelayMinutes,
        int expectedDelaySeconds)
    {
        // Arrange
        var timeProvider = new TestTimeProvider(
            new DateTimeOffset(2026, 12, 10, currentHour, currentMinute, currentSecond, TimeSpan.Zero));
        var helper = new BackgroundScheduleHelper();

        // Act
        var delay = helper.GetDelayUntilNextRun(timeProvider, new TimeOnly(scheduledHour, scheduledMinute));

        // Assert
        Assert.Equal(
            new TimeSpan(expectedDelayHours, expectedDelayMinutes, expectedDelaySeconds),
            delay);
    }

    [Fact]
    public void GetDelayUntilNextRun_NonUtcTimeZone_UsesLocalTimeZone()
    {
        // Arrange
        var utcPlusTwo = TimeZoneInfo.CreateCustomTimeZone("TestPlusTwo", TimeSpan.FromHours(2), "UTC+2", "UTC+2");
        var helper = new BackgroundScheduleHelper();
        var scheduledTime = new TimeOnly(3, 45);

        // 01:00 UTC = 03:00 lokal -> 45 Minuten bis 03:45 lokal
        var beforeScheduledProvider = new TestTimeProvider(
            new DateTimeOffset(2026, 12, 10, 1, 0, 0, TimeSpan.Zero),
            utcPlusTwo);

        // 02:00 UTC = 04:00 lokal -> 23h 45m bis zum nächsten Tag 03:45 lokal
        var afterScheduledProvider = new TestTimeProvider(
            new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero),
            utcPlusTwo);

        // Act
        var delayBefore = helper.GetDelayUntilNextRun(beforeScheduledProvider, scheduledTime);
        var delayAfter = helper.GetDelayUntilNextRun(afterScheduledProvider, scheduledTime);

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(45), delayBefore);
        Assert.Equal(new TimeSpan(23, 45, 0), delayAfter);
    }

    [Theory]
    [InlineData(2026, 3, 28, 4, 3, 45, 21, 45)] // 29.03.2026 Zeitumstellung CET -> CEST (05:00 CET bis 04:45 CEST bzw. 03:45 CEST = 21h 45m)
    [InlineData(2026, 3, 28, 4, 4, 0, 22, 0)]   // 29.03.2026 Zeitumstellung CET -> CEST (05:00 CET bis 04:00 CEST = 22h)
    [InlineData(2026, 10, 24, 3, 3, 45, 23, 45)] // 25.10.2026 Zeitumstellung CEST -> CET (05:00 CEST bis 03:45 CET = 23h 45m)
    [InlineData(2026, 10, 24, 3, 4, 0, 24, 0)]  // 25.10.2026 Zeitumstellung CEST -> CET (05:00 CEST bis 04:00 CET = 24h)
    public void GetDelayUntilNextRun_AcrossDaylightSavingTransition_ReturnsExactUtcDelay(
        int year,
        int month,
        int day,
        int utcHourForLocal0500,
        int scheduledHour,
        int scheduledMinute,
        int expectedHours,
        int expectedMinutes)
    {
        // Arrange
        var berlinTz = GetBerlinOrCentralEuropeanTimeZone();
        var timeProvider = new TestTimeProvider(
            new DateTimeOffset(year, month, day, utcHourForLocal0500, 0, 0, TimeSpan.Zero),
            berlinTz);
        var helper = new BackgroundScheduleHelper();

        // Act
        var delay = helper.GetDelayUntilNextRun(timeProvider, new TimeOnly(scheduledHour, scheduledMinute));

        // Assert
        Assert.Equal(new TimeSpan(expectedHours, expectedMinutes, 0), delay);
    }

    [Fact]
    public void GetDelayUntilNextRun_YearRollover_SchedulesNextYearCorrectly()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));
        var helper = new BackgroundScheduleHelper();

        // Act
        var delay = helper.GetDelayUntilNextRun(timeProvider, new TimeOnly(4, 0));

        // Assert
        Assert.Equal(TimeSpan.FromHours(4.5), delay);
    }
}