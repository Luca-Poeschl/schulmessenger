using Schulmessenger.Application.Helpers;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Helpers;

/// <summary>
/// Unit-Tests für den Schuljahreswechsel (Stichtag September) im SchoolYearHelper.
/// </summary>
public class SchoolYearHelperTests
{
    [Theory]
    [InlineData(2026, 8, 31, 23, 59, 59, "2025/2026")]
    [InlineData(2026, 9, 1, 0, 0, 0, "2026/2027")]
    [InlineData(2026, 12, 31, 23, 59, 59, "2026/2027")]
    [InlineData(2027, 1, 1, 0, 0, 0, "2026/2027")]
    [InlineData(2027, 5, 15, 12, 0, 0, "2026/2027")]
    public void GetCurrentSchoolYear_VariousLocalDates_ReturnsExpectedSchoolYear(
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second,
        string expectedSchoolYear)
    {
        // Arrange
        var timeProvider = new TestTimeProvider(
            new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.Zero));

        // Act
        var result = SchoolYearHelper.GetCurrentSchoolYear(timeProvider);

        // Assert
        Assert.Equal(expectedSchoolYear, result);
    }

    [Fact]
    public void GetCurrentSchoolYear_UsesLocalTimeZoneInsteadOfUtc()
    {
        // Arrange: UTC ist noch 31.08. 22:30, in UTC+2 bereits 01.09. 00:30
        var utcPlusTwo = TimeZoneInfo.CreateCustomTimeZone("TestPlusTwo", TimeSpan.FromHours(2), "UTC+2", "UTC+2");
        var lateAugustProvider = new TestTimeProvider(
            new DateTimeOffset(2026, 8, 31, 22, 30, 0, TimeSpan.Zero),
            utcPlusTwo);

        // UTC ist schon 01.09. 01:00, in UTC-2 noch 31.08. 23:00
        var utcMinusTwo = TimeZoneInfo.CreateCustomTimeZone("TestMinusTwo", TimeSpan.FromHours(-2), "UTC-2", "UTC-2");
        var earlySeptemberProvider = new TestTimeProvider(
            new DateTimeOffset(2026, 9, 1, 1, 0, 0, TimeSpan.Zero),
            utcMinusTwo);

        // Act & Assert
        Assert.Equal("2026/2027", SchoolYearHelper.GetCurrentSchoolYear(lateAugustProvider));
        Assert.Equal("2025/2026", SchoolYearHelper.GetCurrentSchoolYear(earlySeptemberProvider));
    }
}