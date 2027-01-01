using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Schulmessenger.Api.Controllers;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Controllers;

/// <summary>
/// Unit-Tests für den MessageController (Nachrichten abrufen und löschen mit SignalR-Broadcast).
/// </summary>
public class MessageControllerTests
{
    private readonly Mock<IMessageService> _messageServiceMock = new();
    private readonly HubContextMockBundle _hubMock = new();
    private readonly MessageController _controller;

    public MessageControllerTests()
    {
        _controller = new MessageController(_messageServiceMock.Object, _hubMock.HubContext.Object);
    }

    [Fact]
    public async Task GetMessages_ReturnsOkWithMessages()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        IReadOnlyList<MessageDto> expectedMessages =
        [
            new(chatId, Guid.NewGuid(), "Hallo!", senderId, "Max Mustermann", DateTimeOffset.UtcNow, false, false, [])
        ];

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _messageServiceMock
            .Setup(s => s.GetMessages(chatId, senderId, cts.Token))
            .ReturnsAsync(expectedMessages);

        // Act
        var result = await _controller.GetMessages(chatId, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedMessages, okResult.Value);
        _messageServiceMock.Verify(s => s.GetMessages(chatId, senderId, cts.Token), Times.Once);
    }

    [Fact]
    public async Task DeleteMessage_ValidRequest_CallsServiceNotifiesGroupExceptSenderAndReturnsOk()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        const string connectionId = "conn-delete-1";
        using var cts = new CancellationTokenSource();

        var deletedMessage = new MessageDto(
            chatId,
            messageId,
            "Diese Nachricht wurde gelöscht.",
            senderId,
            null,
            DateTimeOffset.UtcNow,
            false,
            true,
            []);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _messageServiceMock
            .Setup(s => s.DeleteMessage(messageId, senderId, cts.Token))
            .ReturnsAsync(deletedMessage);

        // Act
        var result = await _controller.DeleteMessage(messageId, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(deletedMessage, okResult.Value);

        _messageServiceMock.Verify(s => s.DeleteMessage(messageId, senderId, cts.Token), Times.Once);
        _hubMock.Clients.Verify(
            c => c.GroupExcept(
                chatId.ToString(),
                It.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == connectionId)),
            Times.Once);
        _hubMock.GroupExceptClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveDeletedMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], deletedMessage)),
                cts.Token),
            Times.Once);
    }

    [Fact]
    public async Task DeleteMessage_MissingConnectionIdHeader_ThrowsBadHttpRequestExceptionAndDoesNotCallService()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));

        // Act
        Func<Task> act = () => _controller.DeleteMessage(messageId, CancellationToken.None);

        // Assert
        var ex = await Assert.ThrowsAsync<BadHttpRequestException>(act);
        Assert.Equal("Keine Websocket-Verbindung aktiv!", ex.Message);
        _messageServiceMock.Verify(
            s => s.DeleteMessage(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}