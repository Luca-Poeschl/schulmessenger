using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Schulmessenger.Api.BackgroundServices;
using Schulmessenger.Api.Helpers;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.BackgroundServices;

/// <summary>
/// Testet die tägliche Planung, Fehlerbehandlung und SignalR-Benachrichtigungen des ClassGroupBackgroundService.
/// </summary>
public class ClassGroupBackgroundServiceTests
{
    private static readonly AdminClassGroupSyncResultDto EmptyAdminResult = new([], [], []);
    private readonly Mock<IClassGroupSyncService> _syncServiceMock = new();
    private readonly Mock<ILogger<ClassGroupBackgroundService>> _loggerMock = new();
    private readonly HubContextMockBundle _hubMock = new();

    private ClassGroupBackgroundService CreateService(TimeProvider timeProvider)
    {
        var scopeFactoryMock = new Mock<IServiceScopeFactory>();
        var scopeMock = new Mock<IServiceScope>();
        var serviceProviderMock = new Mock<IServiceProvider>();

        serviceProviderMock
            .Setup(sp => sp.GetService(typeof(IClassGroupSyncService)))
            .Returns(_syncServiceMock.Object);
        scopeMock.SetupGet(s => s.ServiceProvider).Returns(serviceProviderMock.Object);
        scopeFactoryMock.Setup(sf => sf.CreateScope()).Returns(scopeMock.Object);

        return new ClassGroupBackgroundService(
            scopeFactoryMock.Object,
            timeProvider,
            _loggerMock.Object,
            _hubMock.HubContext.Object,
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
    public async Task ExecuteAsync_RunsInitialSyncImmediatelyOnStartup()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 10, 10, 2, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([], [], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _syncServiceMock.Verify(s => s.SyncClassGroups(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ArchivedClassGroupMessages_BroadcastsReceiveMessageAndChatSystemArchived()
    {
        // Arrange
        var chatId = Guid.NewGuid();
        var archivedMsg = new MessageDto(
            chatId,
            Guid.NewGuid(),
            "Diese Klassengruppe wurde zum Schuljahresende automatisch archiviert.",
            null,
            "System",
            DateTimeOffset.UtcNow,
            true,
            false,
            []);

        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([archivedMsg], [chatId], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], archivedMsg)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ChatSystemArchived",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], chatId)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_NewlyCreatedClassGroupMessages_BroadcastsReceiveMessageWithoutChatSystemArchived()
    {
        // Arrange
        var chatId = Guid.NewGuid();
        var createdMsg = new MessageDto(
            chatId,
            Guid.NewGuid(),
            "Klassengruppe BFS25 2026/2027 wurde automatisch erstellt.",
            null,
            "System",
            DateTimeOffset.UtcNow,
            true,
            false,
            []);

        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([createdMsg], [], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], createdMsg)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ChatSystemArchived",
                It.IsAny<object?[]>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_MixedArchivedAndCreatedMessages_SendsChatSystemArchivedOnlyForArchivedChats()
    {
        // Arrange
        var archivedChatId = Guid.NewGuid();
        var createdChatId = Guid.NewGuid();
        var archivedMsg = new MessageDto(
            archivedChatId,
            Guid.NewGuid(),
            "Diese Klassengruppe wurde zum Schuljahresende automatisch archiviert.",
            null,
            "System",
            DateTimeOffset.UtcNow,
            true,
            false,
            []);
        var createdMsg = new MessageDto(
            createdChatId,
            Guid.NewGuid(),
            "Klassengruppe BFS25 2026/2027 wurde automatisch erstellt.",
            null,
            "System",
            DateTimeOffset.UtcNow,
            true,
            false,
            []);

        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([archivedMsg, createdMsg], [archivedChatId], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], archivedMsg)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], createdMsg)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ChatSystemArchived",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], archivedChatId)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ChatSystemArchived",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], createdChatId)),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(2, 30, 1.5)]
    [InlineData(4, 0, 24.0)]
    [InlineData(5, 15, 22.75)]
    public async Task ExecuteAsync_SchedulesNextRunAt0400LocalTime(int hour, int minute, double expectedHours)
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 10, 10, hour, minute, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([], [], EmptyAdminResult));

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
    [InlineData(2026, 3, 28, 4, 22)] // 29.03.2026 Zeitumstellung CET -> CEST (23h-Tag, 05:00 CET bis 04:00 CEST = 22h)
    [InlineData(2026, 10, 24, 3, 24)] // 25.10.2026 Zeitumstellung CEST -> CET (25h-Tag, 05:00 CEST bis 04:00 CET = 24h)
    public async Task ExecuteAsync_AcrossDaylightSavingTransition_SchedulesExactDelayTo0400LocalTime(
        int year,
        int month,
        int day,
        int utcHourForLocal0500,
        int expectedDelayHours)
    {
        // Arrange
        var berlinTz = GetBerlinOrCentralEuropeanTimeZone();
        var timeProvider = new TestTimeProvider(
            new DateTimeOffset(year, month, day, utcHourForLocal0500, 0, 0, TimeSpan.Zero),
            berlinTz);

        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([], [], EmptyAdminResult));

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
    public async Task ExecuteAsync_WhenTimeReachesNextScheduledRun_ExecutesSyncAgain()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 10, 10, 2, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([], [], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);

        timeProvider.Advance(TimeSpan.FromHours(2));
        await timeProvider.WaitForTimerCountAsync(2);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _syncServiceMock.Verify(s => s.SyncClassGroups(It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Equal([TimeSpan.FromHours(2), TimeSpan.FromHours(24)], timeProvider.RecordedDelays);
    }

    [Fact]
    public async Task ExecuteAsync_WhenSyncThrowsException_LogsErrorAndContinuesScheduledLoop()
    {
        // Arrange
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 10, 10, 2, 0, 0, TimeSpan.Zero));
        var expectedException = new InvalidOperationException("KlaTapp down");
        _syncServiceMock
            .SetupSequence(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ThrowsAsync(expectedException)
            .ReturnsAsync(new ClassGroupSyncResultDto([], [], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);

        timeProvider.Advance(TimeSpan.FromHours(2));
        await timeProvider.WaitForTimerCountAsync(2);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _syncServiceMock.Verify(s => s.SyncClassGroups(It.IsAny<CancellationToken>()), Times.Exactly(2));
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
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 10, 10, 2, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .Setup(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([], [], EmptyAdminResult));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        await service.StopAsync(CancellationToken.None);

        // Assert
        Assert.NotNull(service.ExecuteTask);
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task ExecuteAsync_TargetsExactSignalRGroupsAndHandlesNonCancellationOceAsError()
    {
        // Arrange
        var archivedChatId = Guid.NewGuid();
        var createdChatId = Guid.NewGuid();
        var archivedMsg = new MessageDto(archivedChatId, Guid.NewGuid(), "Archiv", null, "System", DateTimeOffset.UtcNow, true, false, []);
        var createdMsg = new MessageDto(createdChatId, Guid.NewGuid(), "Neu", null, "System", DateTimeOffset.UtcNow, true, false, []);

        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero));
        _syncServiceMock
            .SetupSequence(s => s.SyncClassGroups(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassGroupSyncResultDto([archivedMsg, createdMsg], [archivedChatId], EmptyAdminResult))
            .ThrowsAsync(new TaskCanceledException("HTTP timeout"));

        var service = CreateService(timeProvider);

        // Act
        await service.StartAsync(CancellationToken.None);
        await timeProvider.WaitForTimerCountAsync(1);
        timeProvider.Advance(TimeSpan.FromDays(1));
        await timeProvider.WaitForTimerCountAsync(2);
        await service.StopAsync(CancellationToken.None);

        // Assert
        _hubMock.Clients.Verify(c => c.Group(archivedChatId.ToString()), Times.Exactly(2));
        _hubMock.Clients.Verify(c => c.Group(createdChatId.ToString()), Times.Once);
        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<TaskCanceledException>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}