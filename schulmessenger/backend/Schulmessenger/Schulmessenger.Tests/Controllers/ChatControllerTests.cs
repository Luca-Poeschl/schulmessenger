using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Net.Http.Headers;
using Moq;
using Schulmessenger.Api.Controllers;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Controllers;

/// <summary>
/// Unit-Tests für die Chat-, Gruppen-, Datei- und SignalR-Endpunkte des ChatController.
/// </summary>
public class ChatControllerTests
{
    private readonly Mock<IChatService> _chatServiceMock = new();
    private readonly HubContextMockBundle _hubMock = new();
    private readonly ChatController _controller;

    public ChatControllerTests()
    {
        _controller = new ChatController(_chatServiceMock.Object, _hubMock.HubContext.Object);
    }

    [Fact]
    public async Task GetChats_ReturnsOkWithChats()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        IReadOnlyList<ChatDto> expectedChats =
        [
            CreateChatDto(Guid.NewGuid(), "Klasse 10A", ChatType.Groupchat)
        ];

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetChats(senderId, cts.Token))
            .ReturnsAsync(expectedChats);

        // Act
        var result = await _controller.GetChats(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedChats, okResult.Value);
        _chatServiceMock.Verify(s => s.GetChats(senderId, cts.Token), Times.Once);
    }

    [Fact]
    public async Task GetChatUsers_ReturnsOkWithUsers()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        IReadOnlyCollection<UserOnChatInfoDto> expectedUsers =
        [
            new(senderId, "Max", "Mustermann", UserRole.Student, true, "10A")
        ];

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetChatUsers(chatId, senderId, cts.Token))
            .ReturnsAsync(expectedUsers);

        // Act
        var result = await _controller.GetChatUsers(chatId, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedUsers, okResult.Value);
        _chatServiceMock.Verify(s => s.GetChatUsers(chatId, senderId, cts.Token), Times.Once);
    }

    [Fact]
    public async Task CreateChat_WhenServiceReturnsNull_ThrowsArgumentException()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var dto = new ChatCreateDto("Gruppe", null, ChatType.Groupchat, [new(Guid.NewGuid())]);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.CreateChat(dto, senderId, CancellationToken.None))
            .ReturnsAsync((ChatDto?)null);

        // Act
        Func<Task> act = () => _controller.CreateChat(dto, CancellationToken.None);

        // Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Fehler beim Erstellen des Chats!", exception.Message);
        _hubMock.Clients.Verify(c => c.Users(It.IsAny<IReadOnlyList<string>>()), Times.Never);
        _hubMock.Clients.Verify(c => c.User(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CreateChat_Groupchat_BroadcastsToAllMembersAndReturnsOk()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var dto = new ChatCreateDto("Projekt", "Physik", ChatType.Groupchat, [new(user1), new(user2)]);
        var createdChat = CreateChatDto(Guid.NewGuid(), "Projekt", ChatType.Groupchat);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.CreateChat(dto, senderId, cts.Token))
            .ReturnsAsync(createdChat);

        // Act
        var result = await _controller.CreateChat(dto, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(createdChat, okResult.Value);

        _hubMock.Clients.Verify(
            c => c.Users(It.Is<IReadOnlyList<string>>(ids =>
                ids.Count == 3 &&
                ids.Contains(user1.ToString()) &&
                ids.Contains(user2.ToString()) &&
                ids.Contains(senderId.ToString()))),
            Times.Once);
        _hubMock.UsersClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveNewChat",
                It.Is<object?[]>(args =>
                    args.Length == 2 &&
                    Equals(args[0], createdChat) &&
                    Equals(args[1], senderId)),
                cts.Token),
            Times.Once);
        _hubMock.Clients.Verify(c => c.User(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CreateChat_DirectChat_BroadcastsToBothUsersAndReturnsOk()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var dto = new ChatCreateDto(null, null, ChatType.Direct, [new(otherUserId)]);
        var createdChat = CreateChatDto(Guid.NewGuid(), "Laura Schmidt", ChatType.Direct, otherUserId);

        var senderProxyMock = new Mock<IClientProxy>();
        var otherUserProxyMock = new Mock<IClientProxy>();
        _hubMock.Clients.Setup(c => c.User(senderId.ToString())).Returns(senderProxyMock.Object);
        _hubMock.Clients.Setup(c => c.User(otherUserId.ToString())).Returns(otherUserProxyMock.Object);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId, firstName: "Erika", lastName: "Musterfrau"));
        _chatServiceMock
            .Setup(s => s.CreateChat(dto, senderId, cts.Token))
            .ReturnsAsync(createdChat);

        // Act
        var result = await _controller.CreateChat(dto, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(createdChat, okResult.Value);

        senderProxyMock.Verify(
            p => p.SendCoreAsync(
                "ReceiveNewChat",
                It.Is<object?[]>(args =>
                    args.Length == 2 &&
                    Equals(args[0], createdChat) &&
                    Equals(args[1], senderId)),
                cts.Token),
            Times.Once);

        var expectedOtherUserChat = createdChat with { Name = "Erika Musterfrau", OtherUserId = senderId };
        otherUserProxyMock.Verify(
            p => p.SendCoreAsync(
                "ReceiveNewChat",
                It.Is<object?[]>(args =>
                    args.Length == 2 &&
                    Equals(args[0], expectedOtherUserChat) &&
                    Equals(args[1], senderId)),
                cts.Token),
            Times.Once);
    }

    [Fact]
    public async Task CreateChat_WhenServiceReturnsClassGroup_ThrowsArgumentExceptionAndDoesNotBroadcast()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var dto = new ChatCreateDto("Klasse", null, ChatType.ClassGroup, [new(Guid.NewGuid())]);
        var createdChat = CreateChatDto(Guid.NewGuid(), "Klasse", ChatType.ClassGroup);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.CreateChat(dto, senderId, CancellationToken.None))
            .ReturnsAsync(createdChat);

        // Act
        Func<Task> act = () => _controller.CreateChat(dto, CancellationToken.None);

        // Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Ungültiger Chattyp übergeben!", exception.Message);
        _hubMock.Clients.Verify(c => c.Users(It.IsAny<IReadOnlyList<string>>()), Times.Never);
        _hubMock.Clients.Verify(c => c.User(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task LeaveChat_WhenLeaveAndPromotionMessagesExist_RemovesFromGroupBroadcastsAndReturnsNoContent()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var newAdminId = Guid.NewGuid();
        const string connectionId = "conn-leave-1";
        using var cts = new CancellationTokenSource();
        var leaveMessage = CreateSystemMessageDto(chatId, "Max Mustermann hat den Chat verlassen.");
        var promotionMessage = CreateSystemMessageDto(chatId, "Lisa ist jetzt Admin.");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.LeaveChat(chatId, senderId, cts.Token))
            .ReturnsAsync(new ChatLeaveResultDto(leaveMessage, promotionMessage, newAdminId));

        // Act
        var result = await _controller.LeaveChat(chatId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _hubMock.Groups.Verify(
            g => g.RemoveFromGroupAsync(connectionId, chatId.ToString(), cts.Token),
            Times.Once);
        _hubMock.Clients.Verify(c => c.Group(chatId.ToString()), Times.Exactly(4));

        VerifyGroupCall("ReceiveUserLeftChat", [chatId, senderId], cts.Token);
        VerifyGroupCall("ReceiveMessage", [leaveMessage], cts.Token);
        VerifyGroupCall("ReceiveMessage", [promotionMessage], cts.Token);
        VerifyGroupCall("ReceiveUserPromoted", [chatId, newAdminId.ToString()], cts.Token);
    }

    [Fact]
    public async Task LeaveChat_WhenLeaveMessageIsNull_RemovesFromGroupWithoutBroadcasting()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        const string connectionId = "conn-leave-last";
        using var cts = new CancellationTokenSource();

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.LeaveChat(chatId, senderId, cts.Token))
            .ReturnsAsync(new ChatLeaveResultDto(null));

        // Act
        var result = await _controller.LeaveChat(chatId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _hubMock.Groups.Verify(
            g => g.RemoveFromGroupAsync(connectionId, chatId.ToString(), cts.Token),
            Times.Once);
        _hubMock.Clients.Verify(c => c.Group(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task LeaveChat_WhenOnlyLeaveMessageExists_BroadcastsLeaveAndMessageWithoutPromotion()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        const string connectionId = "conn-leave-only";
        using var cts = new CancellationTokenSource();
        var leaveMessage = CreateSystemMessageDto(chatId, "Max Mustermann hat die Gruppe verlassen.");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.LeaveChat(chatId, senderId, cts.Token))
            .ReturnsAsync(new ChatLeaveResultDto(leaveMessage));

        // Act
        var result = await _controller.LeaveChat(chatId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _hubMock.Groups.Verify(
            g => g.RemoveFromGroupAsync(connectionId, chatId.ToString(), cts.Token),
            Times.Once);
        _hubMock.Clients.Verify(c => c.Group(chatId.ToString()), Times.Exactly(2));
        VerifyGroupCall("ReceiveUserLeftChat", [chatId, senderId], cts.Token);
        VerifyGroupCall("ReceiveMessage", [leaveMessage], cts.Token);
    }

    [Fact]
    public async Task RemoveUserFromChat_BroadcastsAndReturnsNoContent()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var targetUserId = Guid.NewGuid();
        const string connectionId = "conn-remove-1";
        using var cts = new CancellationTokenSource();
        var systemMessage = CreateSystemMessageDto(chatId, "Nutzer entfernt.");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.RemoveUserFromChat(chatId, targetUserId, senderId, cts.Token))
            .ReturnsAsync(systemMessage);

        // Act
        var result = await _controller.RemoveUserFromChat(chatId, targetUserId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _chatServiceMock.Verify(s => s.RemoveUserFromChat(chatId, targetUserId, senderId, cts.Token), Times.Once);
        VerifyGroupExceptCall(chatId, connectionId, "ReceiveUserRemovedFromChat", [chatId, targetUserId], cts.Token);
        _hubMock.Clients.Verify(c => c.Group(chatId.ToString()), Times.Once);
        VerifyGroupCall("ReceiveMessage", [systemMessage], cts.Token);
    }

    [Fact]
    public async Task DeleteChat_BroadcastsAndReturnsNoContent()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        const string connectionId = "conn-delete-chat";
        using var cts = new CancellationTokenSource();

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.DeleteChat(chatId, senderId, cts.Token))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _controller.DeleteChat(chatId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _chatServiceMock.Verify(s => s.DeleteChat(chatId, senderId, cts.Token), Times.Once);
        VerifyGroupExceptCall(chatId, connectionId, "ReceiveChatDeleted", [chatId], cts.Token);
    }

    [Fact]
    public async Task PromoteUser_BroadcastsAndReturnsNoContent()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var targetUserId = Guid.NewGuid();
        const string connectionId = "conn-promote-1";
        using var cts = new CancellationTokenSource();
        var systemMessage = CreateSystemMessageDto(chatId, "Nutzer wurde zum Admin ernannt.");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.PromoteUser(chatId, targetUserId, senderId, cts.Token))
            .ReturnsAsync(systemMessage);

        // Act
        var result = await _controller.PromoteUser(chatId, targetUserId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _chatServiceMock.Verify(s => s.PromoteUser(chatId, targetUserId, senderId, cts.Token), Times.Once);
        VerifyGroupExceptCall(chatId, connectionId, "ReceiveUserPromoted", [chatId, targetUserId], cts.Token);
        _hubMock.Clients.Verify(c => c.Group(chatId.ToString()), Times.Once);
        VerifyGroupCall("ReceiveMessage", [systemMessage], cts.Token);
    }

    [Fact]
    public async Task DemoteUser_BroadcastsAndReturnsNoContent()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var targetUserId = Guid.NewGuid();
        const string connectionId = "conn-demote-1";
        using var cts = new CancellationTokenSource();
        var systemMessage = CreateSystemMessageDto(chatId, "Admin-Rechte entzogen.");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.DemoteUser(chatId, targetUserId, senderId, cts.Token))
            .ReturnsAsync(systemMessage);

        // Act
        var result = await _controller.DemoteUser(chatId, targetUserId, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _chatServiceMock.Verify(s => s.DemoteUser(chatId, targetUserId, senderId, cts.Token), Times.Once);
        VerifyGroupExceptCall(chatId, connectionId, "ReceiveUserDemoted", [chatId, targetUserId], cts.Token);
        _hubMock.Clients.Verify(c => c.Group(chatId.ToString()), Times.Once);
        VerifyGroupCall("ReceiveMessage", [systemMessage], cts.Token);
    }

    [Fact]
    public async Task AddUser_BroadcastsForEachAddedUserAndReturnsOk()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var user1Id = Guid.NewGuid();
        var user2Id = Guid.NewGuid();
        const string connectionId = "conn-add-1";
        using var cts = new CancellationTokenSource();

        var dto = new ChatUsersAddDto([user1Id, user2Id]);
        var addedUser1 = new UserOnChatInfoDto(user1Id, "Anna", "A", UserRole.Student, false, "10A");
        var addedUser2 = new UserOnChatInfoDto(user2Id, "Ben", "B", UserRole.Student, false, "10B");
        var sysMsg1 = CreateSystemMessageDto(chatId, "Anna A wurde hinzugefügt.");
        var sysMsg2 = CreateSystemMessageDto(chatId, "Ben B wurde hinzugefügt.");
        IReadOnlyCollection<ChatUsersAddResponseDto> serviceResponses =
        [
            new(addedUser1, sysMsg1),
            new(addedUser2, sysMsg2)
        ];
        var chatDto = CreateChatDto(chatId, "Lerngruppe", ChatType.Groupchat);

        var user1ProxyMock = new Mock<IClientProxy>();
        var user2ProxyMock = new Mock<IClientProxy>();
        _hubMock.Clients.Setup(c => c.User(user1Id.ToString())).Returns(user1ProxyMock.Object);
        _hubMock.Clients.Setup(c => c.User(user2Id.ToString())).Returns(user2ProxyMock.Object);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId),
            connectionId);
        _chatServiceMock
            .Setup(s => s.AddUsersToChat(dto, chatId, senderId, cts.Token))
            .ReturnsAsync(serviceResponses);
        _chatServiceMock
            .Setup(s => s.GetChat(chatId, senderId, cts.Token))
            .ReturnsAsync(chatDto);

        // Act
        var result = await _controller.AddUser(chatId, dto, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        var returnedUsers = Assert.IsAssignableFrom<IEnumerable<UserOnChatInfoDto>>(okResult.Value);
        Assert.Equal([addedUser1, addedUser2], returnedUsers);

        _hubMock.Clients.Verify(
            c => c.GroupExcept(
                chatId.ToString(),
                It.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == connectionId)),
            Times.Exactly(2));
        _hubMock.Clients.Verify(c => c.Group(chatId.ToString()), Times.Exactly(2));

        foreach (var response in serviceResponses)
        {
            _hubMock.GroupExceptClientProxy.Verify(
                p => p.SendCoreAsync(
                    "ReceiveUserAdded",
                    It.Is<object?[]>(args =>
                        args.Length == 2 &&
                        Equals(args[0], chatId) &&
                        Equals(args[1], response.AddedUser)),
                    cts.Token),
                Times.Once);

            VerifyGroupCall("ReceiveMessage", [response.SystemMessage], cts.Token);
        }

        user1ProxyMock.Verify(
            p => p.SendCoreAsync(
                "ReceiveNewChat",
                It.Is<object?[]>(args =>
                    args.Length == 2 &&
                    Equals(args[0], chatDto) &&
                    Equals(args[1], senderId)),
                cts.Token),
            Times.Once);
        user2ProxyMock.Verify(
            p => p.SendCoreAsync(
                "ReceiveNewChat",
                It.Is<object?[]>(args =>
                    args.Length == 2 &&
                    Equals(args[0], chatDto) &&
                    Equals(args[1], senderId)),
                cts.Token),
            Times.Once);
    }

    [Fact]
    public async Task UploadAttachment_EmptyFile_ThrowsArgumentException()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var emptyFile = new FormFile(Stream.Null, 0, 0, "file", "empty.txt");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));

        // Act
        Func<Task> act = () => _controller.UploadAttachment(chatId, emptyFile, CancellationToken.None);

        // Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Datei ist leer!", exception.Message);
        _chatServiceMock.Verify(
            s => s.UploadAttachment(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<long>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UploadAttachment_ValidFile_ReturnsOk()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        byte[] content = "hello attachment"u8.ToArray();
        await using var stream = new MemoryStream(content);
        var file = new FormFile(stream, 0, content.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var expectedAttachment = new MessageAttachmentDto(Guid.NewGuid(), "notes.txt", content.Length, "text/plain");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.UploadAttachment(
                chatId,
                senderId,
                It.IsAny<Stream>(),
                "notes.txt",
                "text/plain",
                content.Length,
                cts.Token))
            .ReturnsAsync(expectedAttachment);

        // Act
        var result = await _controller.UploadAttachment(chatId, file, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedAttachment, okResult.Value);
    }

    [Fact]
    public async Task GetAttachment_DownloadTrue_ReturnsFileWithDownloadName()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var attachment = new MessageAttachmentFileDto("pdf-content"u8.ToArray(), "application/pdf", "report.pdf");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetAttachment(chatId, attachmentId, senderId, cts.Token))
            .ReturnsAsync(attachment);

        // Act
        var result = await _controller.GetAttachment(chatId, attachmentId, true, cts.Token);

        // Assert
        var fileResult = Assert.IsType<FileContentResult>(result);
        Assert.Equal(attachment.Data, fileResult.FileContents);
        Assert.Equal(attachment.ContentType, fileResult.ContentType);
        Assert.Equal(attachment.FileName, fileResult.FileDownloadName);
        Assert.False(_controller.Response.Headers.ContainsKey(HeaderNames.ContentDisposition));
    }

    [Fact]
    public async Task GetAttachment_DownloadFalse_SetsInlineHeaderAndReturnsFile()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var attachment = new MessageAttachmentFileDto("image-bytes"u8.ToArray(), "image/png", "photo.png");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetAttachment(chatId, attachmentId, senderId, cts.Token))
            .ReturnsAsync(attachment);

        // Act
        var result = await _controller.GetAttachment(chatId, attachmentId, false, cts.Token);

        // Assert
        var fileResult = Assert.IsType<FileContentResult>(result);
        Assert.Equal(attachment.Data, fileResult.FileContents);
        Assert.Equal(attachment.ContentType, fileResult.ContentType);
        Assert.True(string.IsNullOrEmpty(fileResult.FileDownloadName));

        Assert.True(_controller.Response.Headers.TryGetValue(HeaderNames.ContentDisposition, out var headerValues));
        var contentDisposition = headerValues.ToString();
        Assert.StartsWith("inline", contentDisposition);
        Assert.Contains(attachment.FileName, contentDisposition);
    }

    [Theory]
    [InlineData("image/svg+xml", "grafik.svg")]
    [InlineData("text/html", "seite.html")]
    public async Task GetAttachment_UnsafeContentTypeWithoutDownloadFlag_ForcesAttachmentDownloadInsteadOfInline(
        string contentType,
        string fileName)
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        var attachment = new MessageAttachmentFileDto("<svg><script>alert(1)</script></svg>"u8.ToArray(),
            contentType, fileName);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetAttachment(chatId, attachmentId, senderId, CancellationToken.None))
            .ReturnsAsync(attachment);

        // Act
        var result = await _controller.GetAttachment(chatId, attachmentId, false, CancellationToken.None);

        // Assert: Aktiver Web-Content wie SVG oder HTML darf im Browser nicht "inline" ausgeliefert werden (XSS-Schutz)
        var fileResult = Assert.IsType<FileContentResult>(result);
        var hasHeader = _controller.Response.Headers.TryGetValue(HeaderNames.ContentDisposition, out var headerValues);
        var headerValue = hasHeader ? headerValues.ToString() : string.Empty;

        var forcesDownload = !string.IsNullOrEmpty(fileResult.FileDownloadName) ||
                             headerValue.StartsWith("attachment", StringComparison.OrdinalIgnoreCase);

        Assert.True(forcesDownload);
        Assert.False(headerValue.StartsWith("inline", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetAttachment_DownloadNull_SetsInlineHeaderAndReturnsFile()
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var attachment = new MessageAttachmentFileDto("image-bytes"u8.ToArray(), "image/png", "photo.png");

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetAttachment(chatId, attachmentId, senderId, cts.Token))
            .ReturnsAsync(attachment);

        // Act
        var result = await _controller.GetAttachment(chatId, attachmentId, null, cts.Token);

        // Assert
        var fileResult = Assert.IsType<FileContentResult>(result);
        Assert.Equal(attachment.Data, fileResult.FileContents);
        Assert.Equal(attachment.ContentType, fileResult.ContentType);
        Assert.True(string.IsNullOrEmpty(fileResult.FileDownloadName));

        Assert.True(_controller.Response.Headers.TryGetValue(HeaderNames.ContentDisposition, out var headerValues));
        var contentDisposition = headerValues.ToString();
        Assert.StartsWith("inline", contentDisposition);
        Assert.Contains(attachment.FileName, contentDisposition);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ArchiveChat_ValidRequest_CallsServiceAndReturnsNoContent(bool archive)
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var dto = new ChatArchiveDto(archive);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.ArchiveChat(chatId, senderId, archive, cts.Token))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _controller.ArchiveChat(chatId, dto, cts.Token);

        // Assert
        Assert.IsType<NoContentResult>(result);
        _chatServiceMock.Verify(s => s.ArchiveChat(chatId, senderId, archive, cts.Token), Times.Once);
    }

    [Theory]
    [InlineData("image/png", "photo.png")]
    [InlineData("IMAGE/PNG", "PHOTO.PNG")]
    [InlineData("application/pdf", "dokument.pdf")]
    public async Task GetAttachment_SafeInlineType_SetsNoSniffHeaderAndInlineContentDisposition(string contentType, string fileName)
    {
        // Arrange
        var senderId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        var attachment = new MessageAttachmentFileDto([1, 2, 3], contentType, fileName);

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _chatServiceMock
            .Setup(s => s.GetAttachment(chatId, attachmentId, senderId, CancellationToken.None))
            .ReturnsAsync(attachment);

        // Act
        var result = await _controller.GetAttachment(chatId, attachmentId, false, CancellationToken.None);

        // Assert
        Assert.IsType<FileContentResult>(result);
        Assert.Equal("nosniff", _controller.Response.Headers["X-Content-Type-Options"].ToString());
        Assert.StartsWith("inline", _controller.Response.Headers[HeaderNames.ContentDisposition].ToString());
    }

    [Fact]
    public void UploadAttachment_Has11MbRequestSizeLimitAttribute()
    {
        // Arrange
        var method = typeof(ChatController).GetMethod(nameof(ChatController.UploadAttachment));

        // Act
        var attributeData = method?
            .GetCustomAttributesData()
            .FirstOrDefault(a => a.AttributeType == typeof(RequestSizeLimitAttribute));

        // Assert
        Assert.NotNull(attributeData);
        var argValue = Assert.Single(attributeData.ConstructorArguments).Value;
        Assert.Equal((long)(11 * 1024 * 1024), argValue);
    }

    private void VerifyGroupExceptCall(
        Guid chatId,
        string connectionId,
        string methodName,
        object?[] expectedArgs,
        CancellationToken cancellationToken)
    {
        _hubMock.Clients.Verify(
            c => c.GroupExcept(
                chatId.ToString(),
                It.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == connectionId)),
            Times.Once);

        _hubMock.GroupExceptClientProxy.Verify(
            p => p.SendCoreAsync(
                methodName,
                It.Is<object?[]>(args => ArgsMatch(args, expectedArgs)),
                cancellationToken),
            Times.Once);
    }

    private void VerifyGroupCall(
        string methodName,
        object?[] expectedArgs,
        CancellationToken cancellationToken)
    {
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                methodName,
                It.Is<object?[]>(args => ArgsMatch(args, expectedArgs)),
                cancellationToken),
            Times.Once);
    }

    private static bool ArgsMatch(object?[] actual, object?[] expected)
    {
        if (actual.Length != expected.Length)
            return false;

        for (var i = 0; i < actual.Length; i++)
        {
            if (!Equals(actual[i], expected[i]))
                return false;
        }

        return true;
    }

    private static ChatDto CreateChatDto(
        Guid chatId,
        string name,
        ChatType chatType,
        Guid? otherUserId = null,
        bool isSystemArchived = false,
        bool isArchived = false) =>
        new(
            chatId,
            name,
            null,
            chatType,
            null,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            isSystemArchived,
            isArchived,
            otherUserId);

    private static MessageDto CreateSystemMessageDto(Guid chatId, string content) =>
        new(
            chatId,
            Guid.NewGuid(),
            content,
            null,
            null,
            DateTimeOffset.UtcNow,
            true,
            false,
            []);
}