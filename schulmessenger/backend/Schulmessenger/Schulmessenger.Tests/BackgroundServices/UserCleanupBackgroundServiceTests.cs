using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Schulmessenger.Api.BackgroundServices;
using Schulmessenger.Api.Helpers;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.BackgroundServices;

/// <summary>
/// Testet den täglichen Ausführungsplan und das Abbruchverhalten des UserCleanupBackgroundService.
/// </summary>
public class UserCleanupBackgroundServiceTests
{
    private readonly Mock<IUserCleanupService> _cleanupServiceMock = new();
    private readonly Mock<ILogger<UserCleanupBackgroundService>> _loggerMock = new();

    private UserCleanupBackgroundService CreateService(TimeProvider timeProvider)
    {
        var scopeFactoryMock = new Mock<IServiceScopeFactory>();
        var scopeMock = new Mock<IServiceScope>();
        var serviceProviderMock = new Mock<IServiceProvider>();

        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IUserCleanupService)))
            .Returns(_cleanupServiceMock.Object);
        scopeMock.SetupGet(s => s.ServiceProvider).Returns(serviceProviderMock.Object);
        scopeFactoryMock.Setup(sf => sf.CreateScope()).Returns(scopeMock.Object);

        return new UserCleanupBackgroundService(
            scopeFactoryMock.Object,
            timeProvider,
            _loggerMock.Object,
            new BackgroundScheduleHelper());
    }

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

    [Fact]
    public async Task ExecuteAsync_RunsInitialCleanupImmediatelyOnStartup()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero));
        _cleanupServiceMock
            .Setup(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _cleanupServiceMock.Verify(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(2, 30, 1.25)]
    [InlineData(3, 45, 24.0)]
    [InlineData(5, 0, 22.75)]
    public async Task ExecuteAsync_SchedulesNextRunAt0345LocalTime(int hour, int minute, double expectedHours)
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 12, 10, hour, minute, 0, TimeSpan.Zero));
        _cleanupServiceMock
            .Setup(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        var delay = Assert.Single(timeProvider.RecordedDelays);
        Assert.Equal(TimeSpan.FromHours(expectedHours), delay);
    }

    [Theory]
    [InlineData(2026, 3, 28, 4, 21.75)] // 29.03.2026 Zeitumstellung CET -> CEST (05:00 CET bis 03:45 CEST = 21h 45m)
    [InlineData(2026, 10, 24, 3, 23.75)] // 25.10.2026 Zeitumstellung CEST -> CET (05:00 CEST bis 03:45 CET = 23h 45m)
    public async Task ExecuteAsync_AcrossDaylightSavingTransition_SchedulesExactDelayTo0345LocalTime(
        int year,
        int month,
        int day,
        int utcHourForLocal0500,
        double expectedDelayHours)
    {
        // Arrange
        var berlinTz = GetBerlinOrCentralEuropeanTimeZone();
        var timeProvider = new TestTimeProvider(
            new DateTimeOffset(year, month, day, utcHourForLocal0500, 0, 0, TimeSpan.Zero),
            berlinTz);

        _cleanupServiceMock
            .Setup(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        var delay = Assert.Single(timeProvider.RecordedDelays);
        Assert.Equal(TimeSpan.FromHours(expectedDelayHours), delay);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTimeReachesNextScheduledRun_ExecutesCleanupAgain()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero));
        _cleanupServiceMock
            .Setup(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);

        var firstDelay = new TimeSpan(1, 45, 0);
        timeProvider.Advance(firstDelay);
        await timeProvider.WaitForTimerCountAsync(2);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _cleanupServiceMock.Verify(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Equal([firstDelay, TimeSpan.FromHours(24)], timeProvider.RecordedDelays);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCleanupThrowsException_LogsErrorAndContinuesScheduledLoop()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero));
        var expectedException = new InvalidOperationException("LDAP down");
        _cleanupServiceMock
            .SetupSequence(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()))
            .ThrowsAsync(expectedException)
            .ReturnsAsync(0);

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);

        timeProvider.Advance(new TimeSpan(1, 45, 0));
        await timeProvider.WaitForTimerCountAsync(2);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _cleanupServiceMock.Verify(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()), Times.Exactly(2));
        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                expectedException,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelledDuringDelay_StopsGracefully()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero));
        _cleanupServiceMock
            .Setup(s => s.CleanupDeletedUsers(It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        Assert.NotNull(service.ExecuteTask);
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
    }
}