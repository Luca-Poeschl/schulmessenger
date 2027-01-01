using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Hubs;

/// <summary>
/// Unit-Tests für SignalR-Gruppenbeitritte, SendMessage-Validierung und Anhänge im SchulmessengerHub.
/// </summary>
public class SchulmessengerHubTests
{
    private static int _userCounter;

    [Fact]
    public async Task OnConnectedAsync_AddsConnectionToAllUserChatGroups()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Max", "Mustermann");
        var otherUser = CreateUser("Erika", "Musterfrau");
        var chat1 = CreateChat("Chat 1");
        var chat2 = CreateChat("Chat 2");
        var unrelatedChat = CreateChat("Unrelated");

        await db.User.AddRangeAsync(user, otherUser);
        await db.Chat.AddRangeAsync(chat1, chat2, unrelatedChat);
        await db.UserChat.AddRangeAsync(
            new UserChat { UserId = user.UserId, ChatId = chat1.ChatId, IsAdmin = true },
            new UserChat { UserId = user.UserId, ChatId = chat2.ChatId, IsAdmin = false },
            new UserChat { UserId = otherUser.UserId, ChatId = unrelatedChat.ChatId, IsAdmin = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        const string connectionId = "conn-hub-1";
        var (hub, _, _, groupsMock) = CreateHub(db, user.UserId, connectionId);

        // Act
        await hub.OnConnectedAsync();

        // Assert
        groupsMock.Verify(
            g => g.AddToGroupAsync(connectionId, chat1.ChatId.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
        groupsMock.Verify(
            g => g.AddToGroupAsync(connectionId, chat2.ChatId.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
        groupsMock.Verify(
            g => g.AddToGroupAsync(connectionId, unrelatedChat.ChatId.ToString(), It.IsAny<CancellationToken>()),
            Times.Never);
        groupsMock.Verify(
            g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task JoinChat_WhenMember_AddsToGroup()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db);
        const string connectionId = "conn-join-ok";
        var (hub, _, _, groupsMock) = CreateHub(db, user.UserId, connectionId);

        // Act
        await hub.JoinChat(chat.ChatId);

        // Assert
        groupsMock.Verify(
            g => g.AddToGroupAsync(connectionId, chat.ChatId.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task JoinChat_WhenNotMember_ThrowsHubException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat("Private Chat");
        await db.User.AddAsync(user);
        await db.Chat.AddAsync(chat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, _, groupsMock) = CreateHub(db, user.UserId, "conn-join-fail");

        // Act
        Func<Task> act = () => hub.JoinChat(chat.ChatId);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("User ist nicht Mitglied der Gruppe!", exception.Message);
        groupsMock.Verify(
            g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LeaveChat_RemovesFromGroup()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var userId = Guid.NewGuid();
        var chatId = Guid.NewGuid();
        const string connectionId = "conn-leave-hub";
        var (hub, _, _, groupsMock) = CreateHub(db, userId, connectionId);

        // Act
        await hub.LeaveChat(chatId);

        // Assert
        groupsMock.Verify(
            g => g.RemoveFromGroupAsync(connectionId, chatId.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendMessage_WhenNotMember_ThrowsHubException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat("Other Chat");
        await db.User.AddAsync(user);
        await db.Chat.AddAsync(chat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        // Act
        Func<Task> act = () => hub.SendMessage(chat.ChatId, "Hallo", "temp-1", null);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("Benutzer nicht gefunden oder nicht Mitglied des Chats!", exception.Message);
        groupProxyMock.Verify(
            p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\n  ")]
    public async Task SendMessage_WhenEmptyTextAndNoAttachments_ThrowsHubException(string? content)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db);
        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        // Act
        Func<Task> act = () => hub.SendMessage(chat.ChatId, content, "temp-empty", []);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("Eine Nachricht muss entweder Text oder eine Datei enthalten!", exception.Message);
        Assert.Equal(0, await db.Message.AsNoTracking().CountAsync());
        groupProxyMock.Verify(
            p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(4001, 0, "Die Eingabe darf maximal 4000 Zeichen betragen!")]
    [InlineData(10, 11, "Es dürfen maximal 10 Dateien gleichzeitig versendet werden!")]
    public async Task SendMessage_WhenTextTooLongOrTooManyAttachments_ThrowsHubException(
        int contentLength,
        int attachmentCount,
        string expectedMessage)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db);
        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);
        var content = new string('x', contentLength);
        List<Guid>? attachmentIds = attachmentCount > 0
            ? Enumerable.Range(0, attachmentCount).Select(_ => Guid.NewGuid()).ToList()
            : null;

        // Act
        Func<Task> act = () => hub.SendMessage(chat.ChatId, content, "temp-limit", attachmentIds);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal(expectedMessage, exception.Message);
        Assert.Equal(0, await db.Message.AsNoTracking().CountAsync());
        groupProxyMock.Verify(
            p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendMessage_ValidTextMessage_SavesMessageUpdatesChatAndBroadcasts()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db, "Anna", "Schulze");
        var (hub, clientsMock, groupProxyMock, _) = CreateHub(db, user.UserId);

        MessageSendDto? broadcastDto = null;
        groupProxyMock
            .Setup(p => p.SendCoreAsync("ReceiveMessage", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) =>
            {
                broadcastDto = Assert.Single(args) as MessageSendDto;
            })
            .Returns(Task.CompletedTask);

        // Act
        await hub.SendMessage(chat.ChatId, "   Hallo Welt!   ", "temp-text-1", null);

        // Assert
        var savedMessage = await db.Message.AsNoTracking().SingleAsync();
        var updatedChat = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == chat.ChatId);

        Assert.Equal(chat.ChatId, savedMessage.ChatId);
        Assert.Equal(user.UserId, savedMessage.SenderId);
        Assert.Equal("Hallo Welt!", savedMessage.Content);
        Assert.False(savedMessage.IsSystemMessage);
        Assert.False(savedMessage.IsDeleted);
        Assert.Equal(savedMessage.MessageId, updatedChat.LastMessageId);

        clientsMock.Verify(c => c.Group(chat.ChatId.ToString()), Times.Once);
        groupProxyMock.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && args[0] is MessageSendDto),
                It.IsAny<CancellationToken>()),
            Times.Once);

        Assert.NotNull(broadcastDto);
        Assert.Equal(chat.ChatId, broadcastDto.ChatId);
        Assert.Equal(savedMessage.MessageId, broadcastDto.MessageId);
        Assert.Equal("Hallo Welt!", broadcastDto.Content);
        Assert.Equal(user.UserId, broadcastDto.SenderId);
        Assert.Equal("Anna Schulze", broadcastDto.SenderName);
        Assert.Equal("temp-text-1", broadcastDto.TempId);
        Assert.Empty(broadcastDto.Attachments);
    }

    [Fact]
    public async Task SendMessage_ValidAttachmentOnlyMessage_LinksAttachmentAndBroadcastsEmptyContent()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db, "Lukas", "Weber");
        var attachment = CreateAttachment(chat.ChatId, user.UserId, "arbeitsblatt.pdf", "application/pdf", [10, 20, 30, 40]);
        await db.MessageAttachment.AddAsync(attachment);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, clientsMock, groupProxyMock, _) = CreateHub(db, user.UserId);

        MessageSendDto? broadcastDto = null;
        groupProxyMock
            .Setup(p => p.SendCoreAsync("ReceiveMessage", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) =>
            {
                broadcastDto = Assert.Single(args) as MessageSendDto;
            })
            .Returns(Task.CompletedTask);

        // Act
        await hub.SendMessage(chat.ChatId, null, "temp-att-1", [attachment.AttachmentId]);

        // Assert
        var savedMessage = await db.Message.AsNoTracking().SingleAsync();
        var updatedChat = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == chat.ChatId);
        var updatedAttachment = await db.MessageAttachment.AsNoTracking()
            .SingleAsync(a => a.AttachmentId == attachment.AttachmentId);

        Assert.Equal(string.Empty, savedMessage.Content);
        Assert.Equal(savedMessage.MessageId, updatedChat.LastMessageId);
        Assert.Equal(savedMessage.MessageId, updatedAttachment.MessageId);

        clientsMock.Verify(c => c.Group(chat.ChatId.ToString()), Times.Once);

        // MessageSendDto.Content ist der Nachrichtentext in der Sprechblase (wie GetMessages).
        // Ohne Text muss Content leer sein, damit in der Blase nicht "1 Anhang" unter dem Anhang steht.
        Assert.NotNull(broadcastDto);
        Assert.Equal(string.Empty, broadcastDto.Content);
        Assert.Equal("Lukas Weber", broadcastDto.SenderName);
        Assert.Equal("temp-att-1", broadcastDto.TempId);
        var dtoAttachment = Assert.Single(broadcastDto.Attachments);
        Assert.Equal(attachment.AttachmentId, dtoAttachment.AttachmentId);
        Assert.Equal("arbeitsblatt.pdf", dtoAttachment.FileName);
        Assert.Equal(attachment.FileSize, dtoAttachment.FileSize);
        Assert.Equal("application/pdf", dtoAttachment.ContentType);
    }

    [Fact]
    public async Task SendMessage_TextAndAttachment_BroadcastsOriginalTextAndAttachment()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db, "Lukas", "Weber");
        var attachment = CreateAttachment(chat.ChatId, user.UserId, "bild.png", "image/png", [1, 2, 3]);
        await db.MessageAttachment.AddAsync(attachment);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        MessageSendDto? broadcastDto = null;
        groupProxyMock
            .Setup(p => p.SendCoreAsync("ReceiveMessage", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) =>
            {
                broadcastDto = Assert.Single(args) as MessageSendDto;
            })
            .Returns(Task.CompletedTask);

        // Act
        await hub.SendMessage(chat.ChatId, "Hier das Foto", "temp-att-text", [attachment.AttachmentId]);

        // Assert
        Assert.NotNull(broadcastDto);
        Assert.Equal("Hier das Foto", broadcastDto.Content);
        Assert.Single(broadcastDto.Attachments);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("otherChat")]
    [InlineData("otherUser")]
    [InlineData("alreadyAssigned")]
    public async Task SendMessage_InvalidOrForeignAttachment_ThrowsHubException(string scenario)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db);
        var otherUser = CreateUser("Erika", "Musterfrau");
        var otherChat = CreateChat("Other Chat");
        await db.User.AddAsync(otherUser);
        await db.Chat.AddAsync(otherChat);

        var existingMessage = new Message
        {
            MessageId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            SenderId = user.UserId,
            Content = "Vorherige Nachricht"
        };
        await db.Message.AddAsync(existingMessage);

        Guid targetAttachmentId;
        switch (scenario)
        {
            case "otherChat":
                var otherChatAttachment = CreateAttachment(otherChat.ChatId, user.UserId, "other.txt", "text/plain", [1, 2]);
                await db.MessageAttachment.AddAsync(otherChatAttachment);
                targetAttachmentId = otherChatAttachment.AttachmentId;
                break;

            case "otherUser":
                var otherUserAttachment = CreateAttachment(chat.ChatId, otherUser.UserId, "foreign.txt", "text/plain", [3, 4]);
                await db.MessageAttachment.AddAsync(otherUserAttachment);
                targetAttachmentId = otherUserAttachment.AttachmentId;
                break;

            case "alreadyAssigned":
                var assignedAttachment = CreateAttachment(chat.ChatId, user.UserId, "used.pdf", "application/pdf", [5, 6], existingMessage.MessageId);
                await db.MessageAttachment.AddAsync(assignedAttachment);
                targetAttachmentId = assignedAttachment.AttachmentId;
                break;

            default:
                targetAttachmentId = Guid.NewGuid();
                break;
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        // Act
        Func<Task> act = () => hub.SendMessage(chat.ChatId, null, "temp-invalid", [targetAttachmentId]);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("Mindestens ein Dateianhang ist ungültig!", exception.Message);
        Assert.Equal(1, await db.Message.AsNoTracking().CountAsync());
        groupProxyMock.Verify(
            p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendMessage_WhenChatIsSystemArchived_ThrowsHubException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Max", "Muster");
        var archivedClassGroup = new Chat
        {
            ChatId = Guid.NewGuid(),
            Name = "5AHIT 2025/2026",
            ChatType = ChatType.ClassGroup,
            SchoolYear = "2025/2026",
            IsSystemArchived = true
        };
        await db.User.AddAsync(user);
        await db.Chat.AddAsync(archivedClassGroup);
        await db.UserChat.AddAsync(new UserChat { UserId = user.UserId, ChatId = archivedClassGroup.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        // Act
        Func<Task> act = () => hub.SendMessage(archivedClassGroup.ChatId, "Hallo?", "temp-sys-arch", null);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("Dieser Chat wurde vom System archiviert und ist schreibgeschützt!", exception.Message);
        Assert.Equal(0, await db.Message.AsNoTracking().CountAsync());
        groupProxyMock.Verify(
            p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendMessage_WhenChatIsPersonallyArchived_ThrowsHubException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Max", "Muster");
        var chat = CreateChat("Archivierter Chat");
        await db.User.AddAsync(user);
        await db.Chat.AddAsync(chat);
        await db.UserChat.AddAsync(new UserChat
        {
            UserId = user.UserId,
            ChatId = chat.ChatId,
            IsArchived = true
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        // Act
        Func<Task> act = () => hub.SendMessage(chat.ChatId, "Hallo?", "temp-pers-arch", null);

        // Assert
        var exception = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("Entarchiviere den Chat zuerst, um diese Aktion auszuführen!", exception.Message);
        Assert.Equal(0, await db.Message.AsNoTracking().CountAsync());
        groupProxyMock.Verify(
            p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendMessage_InActiveClassGroup_SavesMessageAndBroadcasts()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Anna", "Schuelerin");
        var classGroup = new Chat
        {
            ChatId = Guid.NewGuid(),
            Name = "5AHIT 2026/2027",
            ChatType = ChatType.ClassGroup,
            SchoolYear = "2026/2027",
            IsSystemArchived = false
        };
        await db.User.AddAsync(user);
        await db.Chat.AddAsync(classGroup);
        await db.UserChat.AddAsync(new UserChat { UserId = user.UserId, ChatId = classGroup.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);

        // Act
        await hub.SendMessage(classGroup.ChatId, "Guten Morgen!", "temp-class-1", null);

        // Assert
        var savedMessage = await db.Message.AsNoTracking().SingleAsync();
        Assert.Equal("Guten Morgen!", savedMessage.Content);
        groupProxyMock.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && args[0] is MessageSendDto),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SendMessage_DuplicateAttachmentIds_DeduplicatesAndLinksOnce()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db, "Lukas", "Weber");
        var attachment = CreateAttachment(chat.ChatId, user.UserId, "doppelt.pdf", "application/pdf", [1, 2, 3]);
        await db.MessageAttachment.AddAsync(attachment);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);
        MessageSendDto? broadcastDto = null;
        groupProxyMock
            .Setup(p => p.SendCoreAsync("ReceiveMessage", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) =>
            {
                broadcastDto = Assert.Single(args) as MessageSendDto;
            })
            .Returns(Task.CompletedTask);

        // Act
        await hub.SendMessage(chat.ChatId, "Mit Anhang", "temp-dup", [attachment.AttachmentId, attachment.AttachmentId]);

        // Assert
        var savedMessage = await db.Message.AsNoTracking().SingleAsync();
        var updatedAttachment = await db.MessageAttachment.AsNoTracking().SingleAsync();
        Assert.Equal(savedMessage.MessageId, updatedAttachment.MessageId);
        Assert.NotNull(broadcastDto);
        Assert.Single(broadcastDto.Attachments);
    }

    [Fact]
    public async Task SendMessage_ExactBoundary4000CharsAnd10Attachments_Succeeds()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db, "Lukas", "Weber");
        var attachments = Enumerable.Range(1, 10)
            .Select(i => CreateAttachment(chat.ChatId, user.UserId, $"file{i}.txt", "text/plain", [(byte)i]))
            .ToList();
        await db.MessageAttachment.AddRangeAsync(attachments);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, user.UserId);
        var exactContent = new string('a', 4000);
        var attachmentIds = attachments.Select(a => a.AttachmentId).ToList();

        MessageSendDto? broadcastDto = null;
        groupProxyMock
            .Setup(p => p.SendCoreAsync("ReceiveMessage", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) =>
            {
                broadcastDto = Assert.Single(args) as MessageSendDto;
            })
            .Returns(Task.CompletedTask);

        // Act
        await hub.SendMessage(chat.ChatId, exactContent, "temp-max", attachmentIds);

        // Assert
        var savedMessage = await db.Message.AsNoTracking().SingleAsync();
        Assert.Equal(4000, savedMessage.Content.Length);
        Assert.NotNull(broadcastDto);
        Assert.Equal(10, broadcastDto.Attachments.Count);
        Assert.All(await db.MessageAttachment.AsNoTracking().ToListAsync(),
            a => Assert.Equal(savedMessage.MessageId, a.MessageId));
    }

    [Fact]
    public async Task OnConnectedAsync_UserWithZeroChats_DoesNotAddToAnyGroup()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Max", "OhneChats");
        await db.User.AddAsync(user);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        const string connectionId = "conn-zero-chats";
        var (hub, _, _, groupsMock) = CreateHub(db, user.UserId, connectionId);

        // Act
        await hub.OnConnectedAsync();

        // Assert
        groupsMock.Verify(
            g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SendMessage_DirectChat_SavesAndBroadcastsMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Max", "Sender");
        var receiver = CreateUser("Anna", "Empfaenger");
        var directChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Direct
        };
        await db.User.AddRangeAsync(sender, receiver);
        await db.Chat.AddAsync(directChat);
        await db.UserChat.AddRangeAsync(
            new UserChat { UserId = sender.UserId, ChatId = directChat.ChatId, IsAdmin = true },
            new UserChat { UserId = receiver.UserId, ChatId = directChat.ChatId, IsAdmin = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var (hub, _, groupProxyMock, _) = CreateHub(db, sender.UserId);
        MessageSendDto? broadcastDto = null;
        groupProxyMock
            .Setup(p => p.SendCoreAsync("ReceiveMessage", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) =>
            {
                broadcastDto = Assert.Single(args) as MessageSendDto;
            })
            .Returns(Task.CompletedTask);

        // Act
        await hub.SendMessage(directChat.ChatId, "Hallo Direktchat", "temp-dm", null);

        // Assert
        var saved = await db.Message.AsNoTracking().SingleAsync();
        Assert.Equal("Hallo Direktchat", saved.Content);
        Assert.NotNull(broadcastDto);
        Assert.Equal(directChat.ChatId, broadcastDto.ChatId);
        Assert.Equal("Max Sender", broadcastDto.SenderName);
    }

    [Fact]
    public async Task SendMessage_NullAttachmentIdsAndWhitespaceContent_ThrowsHubException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db);
        var (hub, _, _, _) = CreateHub(db, user.UserId);

        // Act
        Func<Task> act = () => hub.SendMessage(chat.ChatId, "   ", "temp-empty", null);

        // Assert
        var ex = await Assert.ThrowsAsync<HubException>(act);
        Assert.Equal("Eine Nachricht muss entweder Text oder eine Datei enthalten!", ex.Message);
    }

    [Fact]
    public async Task SendMessage_4000CharsWithLeadingAndTrailingSpaces_TrimsBeforeLengthCheckAndSucceeds()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var (user, chat) = await SeedMemberAsync(db);
        var (hub, _, _, _) = CreateHub(db, user.UserId);
        var paddedContent = "   " + new string('a', 4000) + "   ";

        // Act
        await hub.SendMessage(chat.ChatId, paddedContent, "temp-trim-4000", null);

        // Assert
        var saved = await db.Message.AsNoTracking().SingleAsync();
        Assert.Equal(4000, saved.Content.Length);
    }

    private static (SchulmessengerHub Hub, Mock<IHubCallerClients> Clients, Mock<IClientProxy> GroupProxy, Mock<IGroupManager> Groups)
        CreateHub(
            TestSchulmessengerDbContext db,
            Guid userId,
            string connectionId = "conn-1")
    {
        var contextMock = new Mock<HubCallerContext>();
        contextMock.Setup(c => c.ConnectionId).Returns(connectionId);
        contextMock.Setup(c => c.User).Returns(ControllerTestHelper.CreateUserPrincipal(userId));

        var clientsMock = new Mock<IHubCallerClients>();
        var groupProxyMock = new Mock<IClientProxy>();
        clientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(groupProxyMock.Object);

        var groupsMock = new Mock<IGroupManager>();

        var hub = new SchulmessengerHub(db)
        {
            Context = contextMock.Object,
            Clients = clientsMock.Object,
            Groups = groupsMock.Object
        };

        return (hub, clientsMock, groupProxyMock, groupsMock);
    }

    private static async Task<(User User, Chat Chat)> SeedMemberAsync(
        TestSchulmessengerDbContext db,
        string firstName = "Max",
        string lastName = "Mustermann")
    {
        var user = CreateUser(firstName, lastName);
        var chat = CreateChat("Test Chat");
        await db.User.AddAsync(user);
        await db.Chat.AddAsync(chat);
        await db.UserChat.AddAsync(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return (user, chat);
    }

    private static User CreateUser(string firstName = "Max", string lastName = "Mustermann")
    {
        var index = Interlocked.Increment(ref _userCounter);
        return new User
        {
            UserId = Guid.NewGuid(),
            Username = $"user{index}",
            FirstName = firstName,
            LastName = lastName,
            Role = UserRole.Student
        };
    }

    private static Chat CreateChat(string name) =>
        new()
        {
            ChatId = Guid.NewGuid(),
            Name = name,
            ChatType = ChatType.Groupchat
        };

    private static MessageAttachment CreateAttachment(
        Guid chatId,
        Guid userId,
        string fileName,
        string contentType,
        byte[] data,
        Guid? messageId = null) =>
        new()
        {
            AttachmentId = Guid.NewGuid(),
            ChatId = chatId,
            UserId = userId,
            FileName = fileName,
            FileSize = data.Length,
            ContentType = contentType,
            Data = data,
            CreatedAt = DateTimeOffset.UtcNow,
            MessageId = messageId
        };
}