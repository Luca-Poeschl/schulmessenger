using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Schulmessenger.Api.Controllers;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Controllers;

/// <summary>
/// Unit-Tests für den AdminController (Rollenautorisierung, Admin-Endpunkte und SignalR-Sync-Benachrichtigungen).
/// </summary>
public class AdminControllerTests
{
    private readonly Mock<IAdminService> _adminServiceMock = new();
    private readonly HubContextMockBundle _hubMock = new();
    private readonly AdminController _controller;

    public AdminControllerTests()
    {
        _controller = new AdminController(_adminServiceMock.Object, _hubMock.HubContext.Object);
    }

    [Fact]
    public void AdminController_HasAuthorizeAttributeForAdministratorRole()
    {
        // Act
        var authorizeAttr = typeof(AdminController).GetCustomAttribute<AuthorizeAttribute>();

        // Assert
        Assert.NotNull(authorizeAttr);
        Assert.Equal("Administrator", authorizeAttr.Roles);
    }

    [Theory]
    [InlineData(typeof(ChatController))]
    [InlineData(typeof(ClassController))]
    [InlineData(typeof(MessageController))]
    [InlineData(typeof(UserController))]
    [InlineData(typeof(SchulmessengerHub))]
    public void NonAdminControllersAndHub_HaveAuthorizeAttributeForStudentAndEmployeeRoles(Type targetType)
    {
        // Act
        var authorizeAttr = targetType.GetCustomAttribute<AuthorizeAttribute>();

        // Assert
        Assert.NotNull(authorizeAttr);
        Assert.NotNull(authorizeAttr.Roles);
        var roles = authorizeAttr.Roles.Split(',', StringSplitOptions.TrimEntries);
        Assert.Contains("Student", roles);
        Assert.Contains("Employee", roles);
        Assert.DoesNotContain("Administrator", roles);
    }

    [Fact]
    public async Task GetAdminStats_ReturnsOkWithStats()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var expectedStats = new AdminStats(12, 345, 80, 3, 4096, 2);
        _adminServiceMock
            .Setup(s => s.GetAdminStats(cts.Token))
            .ReturnsAsync(expectedStats);

        // Act
        var result = await _controller.GetAdminStats(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Equal(expectedStats, okResult.Value);
        _adminServiceMock.Verify(s => s.GetAdminStats(cts.Token), Times.Once);
    }

    [Fact]
    public async Task GetOrphanedAttachments_ReturnsOkWithOrphanedAttachments()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        IReadOnlyCollection<MessageAttachmentDto> expectedAttachments =
        [
            new(Guid.NewGuid(), "verwaist.pdf", 2048, "application/pdf")
        ];
        _adminServiceMock
            .Setup(s => s.GetOrphanedMessageAttachments(cts.Token))
            .ReturnsAsync(expectedAttachments);

        // Act
        var result = await _controller.GetOrphanedAttachments(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedAttachments, okResult.Value);
        _adminServiceMock.Verify(s => s.GetOrphanedMessageAttachments(cts.Token), Times.Once);
    }

    [Fact]
    public async Task DeleteOrphanedAttachments_ReturnsOkWithDeletedCount()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        _adminServiceMock
            .Setup(s => s.DeleteOrphanedMessageAttachments(cts.Token))
            .ReturnsAsync(5);

        // Act
        var result = await _controller.DeleteOrphanedAttachments(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Equal(5, okResult.Value);
        _adminServiceMock.Verify(s => s.DeleteOrphanedMessageAttachments(cts.Token), Times.Once);
    }

    [Fact]
    public async Task GetInactiveUsers_ReturnsOkWithInactiveUsers()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        IReadOnlyCollection<UserDto> expectedUsers =
        [
            new(Guid.NewGuid(), "Tom", "Alt", UserRole.Student, "5AHIT")
        ];
        _adminServiceMock
            .Setup(s => s.GetInactiveUsers(cts.Token))
            .ReturnsAsync(expectedUsers);

        // Act
        var result = await _controller.GetInactiveUsers(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedUsers, okResult.Value);
        _adminServiceMock.Verify(s => s.GetInactiveUsers(cts.Token), Times.Once);
    }

    [Fact]
    public async Task DeleteInactiveUsers_ReturnsOkWithDeletedCount()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        _adminServiceMock
            .Setup(s => s.DeleteInactiveUsers(cts.Token))
            .ReturnsAsync(4);

        // Act
        var result = await _controller.DeleteInactiveUsers(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Equal(4, okResult.Value);
        _adminServiceMock.Verify(s => s.DeleteInactiveUsers(cts.Token), Times.Once);
    }

    [Fact]
    public async Task SyncClassGroups_BroadcastsSystemMessagesAndArchivedChatsAndReturnsAdminSyncResult()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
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

        var adminSyncDto = new AdminClassGroupSyncResultDto(
            [new ChatOnSyncResultDto(createdChatId, "BFS25 2026/2027")],
            [new ChatOnSyncResultDto(archivedChatId, "BFS24 2025/2026")],
            [new ClassDto(Guid.NewGuid(), "BFS25")]);

        var syncResult = new ClassGroupSyncResultDto(
            [archivedMsg, createdMsg],
            [archivedChatId],
            adminSyncDto);

        _adminServiceMock
            .Setup(s => s.SyncClassGroups(cts.Token))
            .ReturnsAsync(syncResult);

        // Act
        var result = await _controller.SyncClassGroups(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(adminSyncDto, okResult.Value);

        _hubMock.Clients.Verify(c => c.Group(archivedChatId.ToString()), Times.Exactly(2));
        _hubMock.Clients.Verify(c => c.Group(createdChatId.ToString()), Times.Once);

        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], archivedMsg)),
                cts.Token),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], createdMsg)),
                cts.Token),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ChatSystemArchived",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], archivedChatId)),
                cts.Token),
            Times.Once);
    }

    [Fact]
    public async Task SyncClassGroups_NoChanges_DoesNotBroadcastAndReturnsOkWithAdminSyncResult()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var emptyAdminDto = new AdminClassGroupSyncResultDto([], [], []);
        var syncResult = new ClassGroupSyncResultDto([], [], emptyAdminDto);

        _adminServiceMock
            .Setup(s => s.SyncClassGroups(cts.Token))
            .ReturnsAsync(syncResult);

        // Act
        var result = await _controller.SyncClassGroups(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(emptyAdminDto, okResult.Value);
        _hubMock.Clients.Verify(c => c.Group(It.IsAny<string>()), Times.Never);
    }
}