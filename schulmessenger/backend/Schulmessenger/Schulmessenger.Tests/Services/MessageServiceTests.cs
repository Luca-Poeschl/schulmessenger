using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Models;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für das Laden, Erstellen von Systemhinweisen und Löschen von Nachrichten im MessageService.
/// </summary>
public class MessageServiceTests
{
    private static int _userCounter;

    private static User CreateUser(string firstName, string lastName, UserRole role = UserRole.Student) => new()
    {
        UserId = Guid.NewGuid(),
        Username = $"u{Interlocked.Increment(ref _userCounter)}",
        FirstName = firstName,
        LastName = lastName,
        Role = role
    };

    private static Chat CreateChat(ChatType chatType, string? name = null) => new()
    {
        ChatId = Guid.NewGuid(),
        ChatType = chatType,
        Name = name
    };

    private static UserChat CreateUserChat(User user, Chat chat, bool isAdmin = false) => new()
    {
        UserId = user.UserId,
        ChatId = chat.ChatId,
        IsAdmin = isAdmin
    };

    private static Message CreateMessage(
        Chat chat,
        User? sender,
        string content,
        DateTimeOffset? sentAt = null,
        bool isSystemMessage = false,
        bool isDeleted = false) => new()
    {
        MessageId = Guid.NewGuid(),
        ChatId = chat.ChatId,
        SenderId = sender?.UserId,
        Content = content,
        SentAt = sentAt ?? DateTimeOffset.UtcNow,
        IsSystemMessage = isSystemMessage,
        IsDeleted = isDeleted
    };

    private static MessageAttachment CreateAttachment(
        Chat chat,
        User user,
        Message message,
        string fileName = "datei.pdf",
        string contentType = "application/pdf",
        byte[]? data = null)
    {
        var bytes = data ?? [1, 2, 3, 4];
        return new MessageAttachment
        {
            AttachmentId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            UserId = user.UserId,
            MessageId = message.MessageId,
            FileName = fileName,
            FileSize = bytes.Length,
            ContentType = contentType,
            Data = bytes,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    [Fact]
    public async Task GetMessages_UserNotInChat_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var outsider = CreateUser("Otto", "Fremd");
        var chat = CreateChat(ChatType.Groupchat, "Klassenchat");

        db.User.AddRange(member, outsider);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.GetMessages(chat.ChatId, outsider.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("User ist nicht Mitglied des Chats!", ex.Message);
    }

    [Fact]
    public async Task GetMessages_ValidMember_ReturnsMessagesOrderedBySentAtWithAttachments()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Paul", "Gruber");
        var chat = CreateChat(ChatType.Groupchat, "Projekt");
        var otherChat = CreateChat(ChatType.Direct);

        var t1 = new DateTimeOffset(2026, 4, 1, 9, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddMinutes(5);
        var t3 = t1.AddMinutes(10);

        var msg2 = CreateMessage(chat, sender, "Zweite Nachricht", t2);
        var msg1 = CreateMessage(chat, null, "Chat erstellt", t1, isSystemMessage: true);
        var msg3 = CreateMessage(chat, sender, "Diese Nachricht wurde gelöscht.", t3, isDeleted: true);
        var otherMsg = CreateMessage(otherChat, sender, "Anderer Chat", t2);

        var attachment = CreateAttachment(chat, sender, msg2, "notes.pdf", "application/pdf", [10, 20, 30]);

        db.User.Add(sender);
        db.Chat.AddRange(chat, otherChat);
        db.UserChat.AddRange(CreateUserChat(sender, chat), CreateUserChat(sender, otherChat));
        db.Message.AddRange(msg2, msg1, msg3, otherMsg);
        db.MessageAttachment.Add(attachment);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.GetMessages(chat.ChatId, sender.UserId);

        // Assert
        Assert.Equal(3, result.Count);
        Assert.Equal([msg1.MessageId, msg2.MessageId, msg3.MessageId], result.Select(m => m.MessageId).ToArray());

        Assert.Equal("System", result[0].SenderName);
        Assert.True(result[0].IsSystemMessage);

        Assert.Equal("Paul Gruber", result[1].SenderName);
        var attDto = Assert.Single(result[1].Attachments);
        Assert.Equal(
            new MessageAttachmentDto(attachment.AttachmentId, "notes.pdf", 3, "application/pdf"),
            attDto);

        Assert.Equal("Paul Gruber", result[2].SenderName);
        Assert.True(result[2].IsDeleted);
    }

    [Fact]
    public async Task CreateSystemMessage_ExistingChat_CreatesSystemMessageAndUpdatesLastMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var chat = CreateChat(ChatType.Groupchat, "Bestehender Chat");

        db.Chat.Add(chat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var dto = await service.CreateSystemMessage(chat.ChatId, "Benutzer beigetreten.");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Assert
        Assert.Equal(chat.ChatId, dto.ChatId);
        Assert.Equal("Benutzer beigetreten.", dto.Content);
        Assert.Null(dto.SenderId);
        Assert.Equal("System", dto.SenderName);
        Assert.True(dto.IsSystemMessage);
        Assert.False(dto.IsDeleted);

        var persistedChat = await db.Chat.AsNoTracking().FirstAsync(c => c.ChatId == chat.ChatId);
        var persistedMessage = await db.Message.AsNoTracking().FirstAsync(m => m.MessageId == dto.MessageId);
        Assert.Equal(dto.MessageId, persistedChat.LastMessageId);
        Assert.True(persistedMessage.IsSystemMessage);
    }

    [Fact]
    public async Task CreateSystemMessage_ChatNotFound_ThrowsException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = new MessageService(db);

        // Act
        var act = () => service.CreateSystemMessage(Guid.NewGuid(), "Unbekannt");

        // Assert
        var ex = await Assert.ThrowsAsync<Exception>(act);
        Assert.Equal("Chat wurde nicht gefunden!", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_MessageNotFound_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(Guid.NewGuid(), Guid.NewGuid());

        // Assert
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(act);
        Assert.Equal("Nachricht wurde nicht gefunden!", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_UserNotMember_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var owner = CreateUser("Max", "Owner");
        var outsider = CreateUser("Eva", "Outsider");
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var message = CreateMessage(chat, owner, "Hallo");

        db.User.AddRange(owner, outsider);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(owner, chat, isAdmin: true));
        db.Message.Add(message);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(message.MessageId, outsider.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("Benutzer nicht gefunden oder nicht Mitglied des Chats!", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_SystemMessage_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var systemMessage = CreateMessage(chat, null, "Systemnachricht", isSystemMessage: true);

        db.User.Add(admin);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(admin, chat, isAdmin: true));
        db.Message.Add(systemMessage);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(systemMessage.MessageId, admin.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("Systemnachrichten können nicht gelöscht werden!", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_AlreadyDeleted_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Max", "Muster");
        var chat = CreateChat(ChatType.Direct);
        var deletedMessage = CreateMessage(chat, sender, "Diese Nachricht wurde gelöscht.", isDeleted: true);

        db.User.Add(sender);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(sender, chat, isAdmin: true));
        db.Message.Add(deletedMessage);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(deletedMessage.MessageId, sender.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("Nachricht wurde bereits gelöscht!", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_DirectChatOtherUsersMessage_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateUser("User", "Eins");
        var user2 = CreateUser("User", "Zwei");
        var directChat = CreateChat(ChatType.Direct);
        var message = CreateMessage(directChat, user1, "Nachricht von User 1");

        db.User.AddRange(user1, user2);
        db.Chat.Add(directChat);
        db.UserChat.AddRange(
            CreateUserChat(user1, directChat, isAdmin: true),
            CreateUserChat(user2, directChat, isAdmin: true));
        db.Message.Add(message);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(message.MessageId, user2.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("Benutzer ist nicht berechtigt, in diesem Chat Nachrichten zu löschen", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_DirectChatOwnMessage_MarksAsDeleted()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateUser("User", "Eins");
        var user2 = CreateUser("User", "Zwei");
        var directChat = CreateChat(ChatType.Direct);
        var message = CreateMessage(directChat, user1, "Eigene Nachricht");

        db.User.AddRange(user1, user2);
        db.Chat.Add(directChat);
        db.UserChat.AddRange(
            CreateUserChat(user1, directChat, isAdmin: true),
            CreateUserChat(user2, directChat, isAdmin: true));
        db.Message.Add(message);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.DeleteMessage(message.MessageId, user1.UserId);

        // Assert
        Assert.True(result.IsDeleted);
        Assert.Equal("User Eins", result.SenderName);
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.Content);

        db.ChangeTracker.Clear();
        var persisted = await db.Message.AsNoTracking().FirstAsync(m => m.MessageId == message.MessageId);
        Assert.True(persisted.IsDeleted);
        Assert.Equal("Diese Nachricht wurde gelöscht.", persisted.Content);
    }

    [Fact]
    public async Task DeleteMessage_GroupchatNonAdminOtherUsersMessage_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var author = CreateUser("Max", "Autor");
        var nonAdmin = CreateUser("Lisa", "Member");
        var groupChat = CreateChat(ChatType.Groupchat, "Projektgruppe");
        var message = CreateMessage(groupChat, author, "Fremde Nachricht");

        db.User.AddRange(author, nonAdmin);
        db.Chat.Add(groupChat);
        db.UserChat.AddRange(
            CreateUserChat(author, groupChat, isAdmin: false),
            CreateUserChat(nonAdmin, groupChat, isAdmin: false));
        db.Message.Add(message);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(message.MessageId, nonAdmin.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("Benutzer ist nicht berechtigt, in diesem Chat Nachrichten zu löschen", ex.Message);
    }

    [Fact]
    public async Task DeleteMessage_GroupchatNonAdminOwnMessage_MarksAsDeleted()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var author = CreateUser("Max", "Autor");
        var groupChat = CreateChat(ChatType.Groupchat, "Projektgruppe");
        var message = CreateMessage(groupChat, author, "Mein eigener Tippfehler");

        db.User.Add(author);
        db.Chat.Add(groupChat);
        db.UserChat.Add(CreateUserChat(author, groupChat, isAdmin: false));
        db.Message.Add(message);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.DeleteMessage(message.MessageId, author.UserId);

        // Assert
        Assert.True(result.IsDeleted);
        Assert.Equal("Max Autor", result.SenderName);
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.Content);
    }

    [Fact]
    public async Task DeleteMessage_GroupchatAdminOtherUsersMessage_MarksAsDeletedAndRemovesAttachments()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var author = CreateUser("Max", "Autor");
        var admin = CreateUser("Eva", "Admin", UserRole.Employee);
        var groupChat = CreateChat(ChatType.Groupchat, "Klasse 5A");

        var targetMessage = CreateMessage(groupChat, author, "Unangemessene Nachricht");
        var otherMessage = CreateMessage(groupChat, admin, "Bleibt erhalten");
        var targetAttachment = CreateAttachment(groupChat, author, targetMessage, "bild.jpg", "image/jpeg", [1, 2]);
        var unrelatedAttachment = CreateAttachment(groupChat, admin, otherMessage, "keep.pdf", "application/pdf", [3]);

        db.User.AddRange(author, admin);
        db.Chat.Add(groupChat);
        db.UserChat.AddRange(
            CreateUserChat(author, groupChat, isAdmin: false),
            CreateUserChat(admin, groupChat, isAdmin: true));
        db.Message.AddRange(targetMessage, otherMessage);
        db.MessageAttachment.AddRange(targetAttachment, unrelatedAttachment);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.DeleteMessage(targetMessage.MessageId, admin.UserId);

        // Assert
        Assert.True(result.IsDeleted);
        Assert.Equal("Max Autor", result.SenderName);
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.Content);
        Assert.Empty(result.Attachments);

        db.ChangeTracker.Clear();
        var persistedMessage = await db.Message.AsNoTracking().FirstAsync(m => m.MessageId == targetMessage.MessageId);
        Assert.True(persistedMessage.IsDeleted);
        Assert.Equal("Diese Nachricht wurde gelöscht.", persistedMessage.Content);
        Assert.False(await db.MessageAttachment.AnyAsync(a => a.AttachmentId == targetAttachment.AttachmentId));
        Assert.True(await db.MessageAttachment.AnyAsync(a => a.AttachmentId == unrelatedAttachment.AttachmentId));
    }

    [Fact]
    public async Task GetMessages_ArchivedAndSystemArchivedChats_StillReturnsMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Leser");
        var personallyArchivedChat = CreateChat(ChatType.Groupchat, "Persönlich archiviert");
        var systemArchivedChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            Name = "5AHIT 2025/2026",
            IsSystemArchived = true
        };
        var msg1 = CreateMessage(personallyArchivedChat, member, "Alte Gruppennachricht");
        var msg2 = CreateMessage(systemArchivedChat, member, "Alte Klassennachricht");

        db.User.Add(member);
        db.Chat.AddRange(personallyArchivedChat, systemArchivedChat);
        db.UserChat.AddRange(
            new UserChat { UserId = member.UserId, ChatId = personallyArchivedChat.ChatId, IsArchived = true },
            new UserChat { UserId = member.UserId, ChatId = systemArchivedChat.ChatId, IsArchived = false });
        db.Message.AddRange(msg1, msg2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var personalMessages = await service.GetMessages(personallyArchivedChat.ChatId, member.UserId);
        var systemMessages = await service.GetMessages(systemArchivedChat.ChatId, member.UserId);

        // Assert
        Assert.Single(personalMessages);
        Assert.Equal("Alte Gruppennachricht", personalMessages[0].Content);
        Assert.Single(systemMessages);
        Assert.Equal("Alte Klassennachricht", systemMessages[0].Content);
    }

    [Fact]
    public async Task DeleteMessage_ArchivedOrSystemArchivedChat_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Max", "Muster");
        var personallyArchivedChat = CreateChat(ChatType.Groupchat, "Persönlich");
        var systemArchivedChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            Name = "5AHIT 2025/2026",
            IsSystemArchived = true
        };
        var msgPersonal = CreateMessage(personallyArchivedChat, user, "In persönlichem Archiv");
        var msgSystem = CreateMessage(systemArchivedChat, user, "In System-Archiv");

        db.User.Add(user);
        db.Chat.AddRange(personallyArchivedChat, systemArchivedChat);
        db.UserChat.AddRange(
            new UserChat { UserId = user.UserId, ChatId = personallyArchivedChat.ChatId, IsArchived = true },
            new UserChat { UserId = user.UserId, ChatId = systemArchivedChat.ChatId, IsArchived = false });
        db.Message.AddRange(msgPersonal, msgSystem);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var actPersonal = () => service.DeleteMessage(msgPersonal.MessageId, user.UserId);
        var actSystem = () => service.DeleteMessage(msgSystem.MessageId, user.UserId);

        // Assert
        var exPersonal = await Assert.ThrowsAsync<InvalidOperationException>(actPersonal);
        var exSystem = await Assert.ThrowsAsync<InvalidOperationException>(actSystem);
        Assert.Equal("Entarchiviere den Chat zuerst, um diese Aktion auszuführen!", exPersonal.Message);
        Assert.Equal("Dieser Chat wurde vom System archiviert und ist schreibgeschützt!", exSystem.Message);
    }

    [Fact]
    public async Task DeleteMessage_ClassGroup_AllowsOwnAndAdminDeletesButForbidsOtherNonAdmin()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var author1 = CreateUser("Max", "Schueler1");
        var author2 = CreateUser("Tim", "Schueler2");
        var otherStudent = CreateUser("Lisa", "Mitglied");
        var admin = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var classGroup = CreateChat(ChatType.ClassGroup, "5AHIT 2026/2027");

        var msgOwn = CreateMessage(classGroup, author1, "Eigene Nachricht");
        var msgOther = CreateMessage(classGroup, author2, "Fremde Nachricht");

        db.User.AddRange(author1, author2, otherStudent, admin);
        db.Chat.Add(classGroup);
        db.UserChat.AddRange(
            CreateUserChat(author1, classGroup, isAdmin: false),
            CreateUserChat(author2, classGroup, isAdmin: false),
            CreateUserChat(otherStudent, classGroup, isAdmin: false),
            CreateUserChat(admin, classGroup, isAdmin: true));
        db.Message.AddRange(msgOwn, msgOther);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act & Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.DeleteMessage(msgOther.MessageId, otherStudent.UserId));

        var ownResult = await service.DeleteMessage(msgOwn.MessageId, author1.UserId);
        Assert.True(ownResult.IsDeleted);

        var adminResult = await service.DeleteMessage(msgOther.MessageId, admin.UserId);
        Assert.True(adminResult.IsDeleted);
    }

    [Fact]
    public async Task CreateSystemMessage_TrackedUnsavedChatInLocal_FindsLocalChatAndSetsLastMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var unsavedChat = CreateChat(ChatType.Groupchat, "Noch nicht gespeichert");
        db.Chat.Add(unsavedChat);

        var service = new MessageService(db);

        // Act
        var dto = await service.CreateSystemMessage(unsavedChat.ChatId, "Lokal getrackt.");

        // Assert
        Assert.Equal(unsavedChat.ChatId, dto.ChatId);
        Assert.Equal(dto.MessageId, unsavedChat.LastMessage?.MessageId);
        Assert.True(dto.IsSystemMessage);
        Assert.Equal("System", dto.SenderName);
    }

    [Fact]
    public async Task GetMessages_DeletedSenderUser_ReturnsDeletedUserPlaceholderInsteadOfSystem()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Leser");
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var t1 = new DateTimeOffset(2026, 4, 1, 9, 0, 0, TimeSpan.Zero);
        var sysMsg = CreateMessage(chat, null, "Gruppe erstellt", t1, isSystemMessage: true);
        var deletedUserMsg = CreateMessage(chat, null, "Alte Nachricht", t1.AddMinutes(1), isSystemMessage: false);

        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat));
        db.Message.AddRange(sysMsg, deletedUserMsg);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.GetMessages(chat.ChatId, member.UserId);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("System", result[0].SenderName);
        Assert.Equal("Gelöschter Benutzer", result[1].SenderName);
        Assert.False(result[1].IsSystemMessage);
    }

    [Fact]
    public async Task DeleteMessage_AdminDeletesMessageOfDeletedUser_ReturnsDeletedUserPlaceholder()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Eva", "Admin", UserRole.Employee);
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var messageFromDeletedUser = CreateMessage(chat, null, "Unpassender Text", isSystemMessage: false);

        db.User.Add(admin);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(admin, chat, isAdmin: true));
        db.Message.Add(messageFromDeletedUser);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.DeleteMessage(messageFromDeletedUser.MessageId, admin.UserId);

        // Assert
        Assert.True(result.IsDeleted);
        Assert.Equal("Gelöschter Benutzer", result.SenderName);
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.Content);
    }

    [Fact]
    public async Task DeleteMessage_NonAdminTriesToDeleteDeletedUserMessage_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied", UserRole.Student);
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var messageFromDeletedUser = CreateMessage(chat, null, "Alte Nachricht");

        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: false));
        db.Message.Add(messageFromDeletedUser);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var act = () => service.DeleteMessage(messageFromDeletedUser.MessageId, member.UserId);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
    }

    [Fact]
    public async Task GetMessages_EmptyChat_ReturnsEmptyList()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat = CreateChat(ChatType.Groupchat, "Leerer Chat");
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.GetMessages(chat.ChatId, member.UserId);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task DeleteMessage_AttachmentOnlyLastMessage_ClearsAttachmentsAndUpdatesContent()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Max", "Sender");
        var chat = CreateChat(ChatType.Groupchat, "AnhangChat");
        var message = CreateMessage(chat, sender, "");
        var attachment = CreateAttachment(chat, sender, message, "foto.png", "image/png", [1, 2, 3]);

        db.User.Add(sender);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(sender, chat));
        db.Message.Add(message);
        db.MessageAttachment.Add(attachment);
        await db.SaveChangesAsync();
        chat.LastMessageId = message.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MessageService(db);

        // Act
        var result = await service.DeleteMessage(message.MessageId, sender.UserId);

        // Assert
        Assert.True(result.IsDeleted);
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.Content);
        Assert.Empty(result.Attachments);
        Assert.Equal(0, await db.MessageAttachment.CountAsync());
        var updatedChat = await db.Chat.AsNoTracking().Include(c => c.LastMessage).SingleAsync();
        Assert.Equal("Diese Nachricht wurde gelöscht.", updatedChat.LastMessage?.Content);
    }
}