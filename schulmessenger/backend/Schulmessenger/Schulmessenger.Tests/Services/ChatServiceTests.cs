using Microsoft.EntityFrameworkCore;
using Moq;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für Chat-Erstellung, Gruppenverwaltung, Berechtigungen, Dateiuploads und Transaktionen im ChatService.
/// </summary>
public class ChatServiceTests
{
    private static int _userCounter;

    private static ChatService CreateService(TestSchulmessengerDbContext db) =>
        new(db, new MessageService(db), new UserService(db));

    private static User CreateUser(string firstName, string lastName, UserRole role = UserRole.Student, Class? studentClass = null)
    {
        var userId = Guid.NewGuid();
        return new User
        {
            UserId = userId,
            Username = $"u{Interlocked.Increment(ref _userCounter)}",
            FirstName = firstName,
            LastName = lastName,
            Role = role,
            Student = role == UserRole.Student ? new Student { UserId = userId, ClassId = studentClass?.ClassId, Class = studentClass } : null,
            Employee = role == UserRole.Employee ? new Employee { UserId = userId } : null
        };
    }

    private static Chat CreateChat(
        ChatType type,
        string? name = null,
        string? description = null,
        bool isSystemArchived = false,
        DateTimeOffset? createdAt = null,
        Guid? classId = null,
        string? schoolYear = null) =>
        new()
        {
            ChatId = Guid.NewGuid(),
            ChatType = type,
            Name = name,
            Description = description,
            IsSystemArchived = isSystemArchived,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
            ClassId = classId,
            SchoolYear = schoolYear
        };

    private static UserChat CreateUserChat(
        User user,
        Chat chat,
        bool isAdmin = false,
        DateTimeOffset? joinedAt = null,
        bool isArchived = false) =>
        new()
        {
            UserId = user.UserId,
            ChatId = chat.ChatId,
            IsAdmin = isAdmin,
            JoinedAt = joinedAt ?? DateTimeOffset.UtcNow,
            IsArchived = isArchived
        };

    private static Message CreateMessage(Chat chat, User? sender, string content, DateTimeOffset? sentAt = null) =>
        new() { MessageId = Guid.NewGuid(), ChatId = chat.ChatId, SenderId = sender?.UserId, Content = content, SentAt = sentAt ?? DateTimeOffset.UtcNow };

    private static MessageAttachment CreateAttachment(Chat chat, User user, Message? message, string fileName, string contentType, byte[] data) =>
        new()
        {
            AttachmentId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            UserId = user.UserId,
            MessageId = message?.MessageId,
            FileName = fileName,
            FileSize = data.Length,
            ContentType = contentType,
            Data = data,
            CreatedAt = DateTimeOffset.UtcNow
        };

    private static async Task<Chat> SeedChatAsync(TestSchulmessengerDbContext db, ChatType type, string? name, params (User User, bool IsAdmin)[] members)
    {
        var chat = CreateChat(type, name);
        db.Chat.Add(chat);
        foreach (var (user, isAdmin) in members)
        {
            if (db.User.Local.All(u => u.UserId != user.UserId) && !await db.User.AnyAsync(u => u.UserId == user.UserId))
                db.User.Add(user);

            db.UserChat.Add(CreateUserChat(user, chat, isAdmin));
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return chat;
    }

    [Fact]
    public async Task GetChat_NotMemberOrNotFound_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var outsider = CreateUser("Eva", "Fremd");
        db.User.Add(outsider);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);

        // Act
        var actNotFound = () => service.GetChat(Guid.NewGuid(), member.UserId);
        var actNotMember = () => service.GetChat(chat.ChatId, outsider.UserId);

        // Assert
        Assert.Equal("Chat nicht gefunden!", (await Assert.ThrowsAsync<ArgumentException>(actNotFound)).Message);
        Assert.Equal("Chat nicht gefunden!", (await Assert.ThrowsAsync<ArgumentException>(actNotMember)).Message);
    }

    [Fact]
    public async Task GetChat_Groupchat_ReturnsChatDtoWithLastMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Lena", "Huber");
        var chat = CreateChat(ChatType.Groupchat, "Projekt", "Infos");
        var msg = CreateMessage(chat, member, "Hallo Gruppe");
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: true));
        db.Message.Add(msg);
        await db.SaveChangesAsync();
        chat.LastMessageId = msg.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.GetChat(chat.ChatId, member.UserId);

        // Assert
        Assert.Equal("Projekt", result.Name);
        Assert.Equal("Infos", result.Description);
        Assert.Equal(ChatType.Groupchat, result.ChatType);
        Assert.Equal(msg.MessageId, result.LastMessageId);
        Assert.Equal("Hallo Gruppe", result.LastMessageContent);
        Assert.Equal("Lena Huber", result.LastMessageSenderName);
        Assert.Null(result.OtherUserId);
    }

    [Fact]
    public async Task GetChat_DirectChat_ReturnsOtherUserNameAndId()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateUser("Max", "Muster");
        var user2 = CreateUser("Anna", "Berger");
        var chat = await SeedChatAsync(db, ChatType.Direct, null, (user1, true), (user2, true));
        var service = CreateService(db);

        // Act
        var result = await service.GetChat(chat.ChatId, user1.UserId);

        // Assert
        Assert.Equal(ChatType.Direct, result.ChatType);
        Assert.Equal("Anna Berger", result.Name);
        Assert.Equal(user2.UserId, result.OtherUserId);
    }

    [Fact]
    public async Task GetChat_And_GetChats_DirectChatWithDeletedOtherUser_ReturnsDeletedUserNameAndNullOtherUserId()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateUser("Max", "Muster");
        var chat = await SeedChatAsync(db, ChatType.Direct, null, (user1, true));
        var service = CreateService(db);

        // Act
        var singleResult = await service.GetChat(chat.ChatId, user1.UserId);
        var listResult = Assert.Single(await service.GetChats(user1.UserId));

        // Assert
        Assert.Equal(ChatType.Direct, singleResult.ChatType);
        Assert.Equal("Gelöschter Benutzer", singleResult.Name);
        Assert.Null(singleResult.OtherUserId);

        Assert.Equal(ChatType.Direct, listResult.ChatType);
        Assert.Equal("Gelöschter Benutzer", listResult.Name);
        Assert.Null(listResult.OtherUserId);
    }

    [Fact]
    public async Task GetChat_LastMessageWithAttachmentsOnly_ReturnsAttachmentCountAsPreview()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Tom", "Bauer");
        var chat = CreateChat(ChatType.Groupchat, "Dateien");
        var msg = CreateMessage(chat, member, "");
        var att1 = CreateAttachment(chat, member, msg, "a.png", "image/png", [1, 2]);
        var att2 = CreateAttachment(chat, member, msg, "b.png", "image/png", [3, 4]);
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: true));
        db.Message.Add(msg);
        db.MessageAttachment.AddRange(att1, att2);
        await db.SaveChangesAsync();
        chat.LastMessageId = msg.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.GetChat(chat.ChatId, member.UserId);

        // Assert
        Assert.Equal("2 Anhänge", result.LastMessageContent);
    }

    [Fact]
    public async Task GetChat_LastMessageWithSingleAttachmentOnly_ReturnsSingularPreview()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Tom", "Bauer");
        var chat = CreateChat(ChatType.Groupchat, "Datei");
        var msg = CreateMessage(chat, member, "");
        var att = CreateAttachment(chat, member, msg, "a.png", "image/png", [1, 2]);
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: true));
        db.Message.Add(msg);
        db.MessageAttachment.Add(att);
        await db.SaveChangesAsync();
        chat.LastMessageId = msg.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.GetChat(chat.ChatId, member.UserId);

        // Assert
        Assert.Equal("1 Anhang", result.LastMessageContent);
    }

    [Fact]
    public async Task GetChat_And_GetChats_ClassGroupAndArchiveFlags_ReturnsExpectedProperties()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Anna", "Schueler");
        var other = CreateUser("Max", "Mitschueler");
        var class5A = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var classGroup = CreateChat(
            ChatType.ClassGroup,
            "5AHIT 2025/2026",
            isSystemArchived: true,
            classId: class5A.ClassId,
            schoolYear: "2025/2026");

        db.Class.Add(class5A);
        db.User.AddRange(user, other);
        db.Chat.Add(classGroup);
        db.UserChat.AddRange(
            CreateUserChat(user, classGroup, isArchived: true),
            CreateUserChat(other, classGroup, isArchived: false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var singleResult = await service.GetChat(classGroup.ChatId, user.UserId);
        var listForUser = await service.GetChats(user.UserId);
        var listForOther = await service.GetChats(other.UserId);

        // Assert
        Assert.Equal(ChatType.ClassGroup, singleResult.ChatType);
        Assert.Equal("5AHIT 2025/2026", singleResult.Name);
        Assert.Null(singleResult.OtherUserId);
        Assert.True(singleResult.IsSystemArchived);
        Assert.True(singleResult.isArchived);

        var userChatDto = Assert.Single(listForUser);
        Assert.True(userChatDto.IsSystemArchived);
        Assert.True(userChatDto.isArchived);

        var otherChatDto = Assert.Single(listForOther);
        Assert.True(otherChatDto.IsSystemArchived);
        Assert.False(otherChatDto.isArchived);
    }

    [Fact]
    public async Task GetChat_LastMessageDeleted_ReturnsDeletedTextAndSenderName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Tom", "Bauer");
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var msg = CreateMessage(chat, member, "Diese Nachricht wurde gelöscht.");
        msg.IsDeleted = true;
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: true));
        db.Message.Add(msg);
        await db.SaveChangesAsync();
        chat.LastMessageId = msg.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.GetChat(chat.ChatId, member.UserId);

        // Assert
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.LastMessageContent);
        Assert.Equal("Tom Bauer", result.LastMessageSenderName);
    }

    [Fact]
    public async Task GetChats_LastMessageDeleted_ReturnsDeletedTextAndSenderName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Tom", "Bauer");
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        var msg = CreateMessage(chat, member, "Diese Nachricht wurde gelöscht.");
        msg.IsDeleted = true;
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat, isAdmin: true));
        db.Message.Add(msg);
        await db.SaveChangesAsync();
        chat.LastMessageId = msg.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = Assert.Single(await service.GetChats(member.UserId));

        // Assert
        Assert.Equal("Diese Nachricht wurde gelöscht.", result.LastMessageContent);
        Assert.Equal("Tom Bauer", result.LastMessageSenderName);
    }

    [Fact]
    public async Task GetChat_And_GetChats_LastMessageFromDeletedUserOrSystem_ReturnsExpectedSenderName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Tom", "Bauer");
        var chatDeletedSender = CreateChat(ChatType.Groupchat, "Gelöschter Absender");
        var chatSystem = CreateChat(ChatType.Groupchat, "Systemnachricht");
        var msgDeletedUser = CreateMessage(chatDeletedSender, null, "Nachricht von gelöschtem User");
        var msgSystem = CreateMessage(chatSystem, null, "Chat wurde erstellt");
        msgSystem.IsSystemMessage = true;

        db.User.Add(member);
        db.Chat.AddRange(chatDeletedSender, chatSystem);
        db.UserChat.AddRange(
            CreateUserChat(member, chatDeletedSender, isAdmin: true),
            CreateUserChat(member, chatSystem, isAdmin: true));
        db.Message.AddRange(msgDeletedUser, msgSystem);
        await db.SaveChangesAsync();
        chatDeletedSender.LastMessageId = msgDeletedUser.MessageId;
        chatSystem.LastMessageId = msgSystem.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var singleDeleted = await service.GetChat(chatDeletedSender.ChatId, member.UserId);
        var singleSystem = await service.GetChat(chatSystem.ChatId, member.UserId);
        var allChats = await service.GetChats(member.UserId);

        // Assert
        Assert.Equal("Gelöschter Benutzer", singleDeleted.LastMessageSenderName);
        Assert.Equal("System", singleSystem.LastMessageSenderName);

        Assert.Equal("Gelöschter Benutzer", allChats.Single(c => c.ChatId == chatDeletedSender.ChatId).LastMessageSenderName);
        Assert.Equal("System", allChats.Single(c => c.ChatId == chatSystem.ChatId).LastMessageSenderName);
    }

    [Fact]
    public async Task GetChats_ReturnsUserChatsOrderedByLastMessageDescending()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser("Mia", "Meier");
        var other = CreateUser("Tim", "Wolf");
        var tOld = new DateTimeOffset(2026, 4, 1, 8, 0, 0, TimeSpan.Zero);
        var chatOld = CreateChat(ChatType.Groupchat, "Alt", createdAt: tOld.AddHours(-2));
        var chatNew = CreateChat(ChatType.Groupchat, "Neu", createdAt: tOld.AddHours(-2));
        var chatNoMsgOld = CreateChat(ChatType.Groupchat, "Leer Alt", createdAt: tOld.AddHours(-1));
        var chatNoMsgNew = CreateChat(ChatType.Groupchat, "Leer Neu", createdAt: tOld.AddHours(3));
        var foreignChat = CreateChat(ChatType.Groupchat, "Fremd");
        var msgOld = CreateMessage(chatOld, user, "Alt", tOld);
        var msgNew = CreateMessage(chatNew, user, "Neu", tOld.AddHours(2));

        db.User.AddRange(user, other);
        db.Chat.AddRange(chatOld, chatNew, chatNoMsgOld, chatNoMsgNew, foreignChat);
        db.UserChat.AddRange(
            CreateUserChat(user, chatOld),
            CreateUserChat(user, chatNew),
            CreateUserChat(user, chatNoMsgOld),
            CreateUserChat(user, chatNoMsgNew),
            CreateUserChat(other, foreignChat));
        db.Message.AddRange(msgOld, msgNew);
        await db.SaveChangesAsync();
        chatOld.LastMessageId = msgOld.MessageId;
        chatNew.LastMessageId = msgNew.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.GetChats(user.UserId);

        // Assert
        Assert.Equal(
            [chatNoMsgNew.ChatId, chatNew.ChatId, chatOld.ChatId, chatNoMsgOld.ChatId],
            result.Select(c => c.ChatId).ToArray());
    }

    [Fact]
    public async Task GetChatUsers_NotMember_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var outsider = CreateUser("Eva", "Fremd");
        db.User.Add(outsider);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);

        // Act
        var act = () => service.GetChatUsers(chat.ChatId, outsider.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Benutzer/Chat nicht gefunden oder nicht Mitglied des Chats!", ex.Message);
    }

    [Fact]
    public async Task GetChatUsers_ValidMember_ReturnsOrderedMembers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class1A = new Class { ClassId = Guid.NewGuid(), ClassName = "1AHIT" };
        var sender = CreateUser("Leo", "Sender", UserRole.Student, class1A);
        var adminStudent = CreateUser("Anna", "Admin", UserRole.Student, class1A);
        var adminEmployee = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var studentWithClass = CreateUser("Ben", "Klasse", UserRole.Student, class1A);
        var studentNoClass = CreateUser("Tim", "Ohne");
        var employee = CreateUser("Max", "Chef", UserRole.Employee);
        db.Class.Add(class1A);
        var chat = await SeedChatAsync(
            db, ChatType.Groupchat, "Gruppe",
            (employee, false), (studentNoClass, false), (adminEmployee, true),
            (studentWithClass, false), (adminStudent, true), (sender, false));
        var service = CreateService(db);

        // Act
        var result = await service.GetChatUsers(chat.ChatId, sender.UserId);

        // Assert
        Guid[] expected = [sender.UserId, adminStudent.UserId, adminEmployee.UserId, studentWithClass.UserId, studentNoClass.UserId, employee.UserId];
        Assert.Equal(expected, result.Select(u => u.UserId).ToArray());
    }

    [Fact]
    public async Task CreateChat_InvalidCreatorOrInvalidUserCount_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Max", "Muster");
        var other1 = CreateUser("Anna", "Eins");
        var other2 = CreateUser("Tim", "Zwei");
        db.User.AddRange(creator, other1, other2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);
        var fiftyUsers = Enumerable.Range(0, 50).Select(_ => new UserOnChatCreateDto(Guid.NewGuid())).ToList();

        // Act
        var actInvalidCreator = () => service.CreateChat(new ChatCreateDto(null, null, ChatType.Direct, [new(other1.UserId)]), Guid.NewGuid());
        var actEmpty = () => service.CreateChat(new ChatCreateDto(null, null, ChatType.Direct, []), creator.UserId);
        var actTooMany = () => service.CreateChat(new ChatCreateDto("G", null, ChatType.Groupchat, fiftyUsers), creator.UserId);
        var actDirectTwo = () => service.CreateChat(new ChatCreateDto(null, null, ChatType.Direct, [new(other1.UserId), new(other2.UserId)]), creator.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actInvalidCreator);
        await Assert.ThrowsAsync<ArgumentException>(actEmpty);
        await Assert.ThrowsAsync<ArgumentException>(actTooMany);
        await Assert.ThrowsAsync<ArgumentException>(actDirectTwo);
    }

    [Fact]
    public async Task CreateChat_DirectChatWithSelf_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Max", "Muster");
        db.User.Add(creator);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var act = () => service.CreateChat(new ChatCreateDto(null, null, ChatType.Direct, [new(creator.UserId)]), creator.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(act);
    }

    [Fact]
    public async Task CreateChat_DirectChatAlreadyExists_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Max", "Muster");
        var other = CreateUser("Anna", "Test");
        await SeedChatAsync(db, ChatType.Direct, null, (creator, true), (other, true));
        var service = CreateService(db);

        // Act
        var act = () => service.CreateChat(new ChatCreateDto(null, null, ChatType.Direct, [new(other.UserId)]), creator.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Es gibt schon einen Direktchat zwischen beiden Benutzern!", ex.Message);
    }

    [Fact]
    public async Task CreateChat_DirectChatValid_CreatesChatWithBothUsersAsAdmin()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Max", "Muster");
        var other = CreateUser("Anna", "Berger");
        db.User.AddRange(creator, other);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.CreateChat(new ChatCreateDto("Ignoriert", "Ignoriert", ChatType.Direct, [new(other.UserId)]), creator.UserId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(ChatType.Direct, result.ChatType);
        Assert.Equal("Anna Berger", result.Name);
        Assert.Equal(other.UserId, result.OtherUserId);
        Assert.Equal("Max Muster hat den Chat erstellt.", result.LastMessageContent);
        var members = await db.UserChat.AsNoTracking().Where(uc => uc.ChatId == result.ChatId).ToListAsync();
        Assert.Equal(2, members.Count);
        Assert.All(members, m => Assert.True(m.IsAdmin));
    }

    [Fact]
    public async Task CreateChat_GroupchatMissingOrTooLongName_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Max", "Muster", UserRole.Employee);
        var member = CreateUser("Anna", "Test");
        db.User.AddRange(creator, member);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var actEmpty = () => service.CreateChat(new ChatCreateDto("   ", null, ChatType.Groupchat, [new(member.UserId)]), creator.UserId);
        var actLong = () => service.CreateChat(new ChatCreateDto(new string('A', 51), null, ChatType.Groupchat, [new(member.UserId)]), creator.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actEmpty);
        await Assert.ThrowsAsync<ArgumentException>(actLong);
    }

    [Fact]
    public async Task CreateChat_GroupchatStudentAddsEmployee_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateUser("Max", "Schueler", UserRole.Student);
        var employee = CreateUser("Eva", "Lehrer", UserRole.Employee);
        db.User.AddRange(student, employee);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var act = () => service.CreateChat(new ChatCreateDto("Gruppe", null, ChatType.Groupchat, [new(employee.UserId)]), student.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Ein Schüler darf keinen Lehrer zu einem Gruppenchat hinzufügen", ex.Message);
    }

    [Fact]
    public async Task CreateChat_GroupchatValid_CreatesChatAndSetsOnlyCreatorAsAdmin()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var otherEmployee = CreateUser("Karl", "Lehrer", UserRole.Employee);
        var student = CreateUser("Mia", "Schueler", UserRole.Student);
        db.User.AddRange(creator, otherEmployee, student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.CreateChat(
            new ChatCreateDto("  Mathe 5A  ", "  Hausübungen  ", ChatType.Groupchat, [new(otherEmployee.UserId), new(student.UserId)]),
            creator.UserId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Mathe 5A", result.Name);
        Assert.Equal("Hausübungen", result.Description);
        var members = await db.UserChat.AsNoTracking().Where(uc => uc.ChatId == result.ChatId).ToListAsync();
        Assert.True(members.Single(m => m.UserId == creator.UserId).IsAdmin);
        Assert.False(members.Single(m => m.UserId == otherEmployee.UserId).IsAdmin);
        Assert.False(members.Single(m => m.UserId == student.UserId).IsAdmin);
    }

    [Fact]
    public async Task CreateChat_ClassGroupType_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var member = CreateUser("Mia", "Schueler", UserRole.Student);
        db.User.AddRange(creator, member);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var act = () => service.CreateChat(
            new ChatCreateDto("5AHIT", null, ChatType.ClassGroup, [new(member.UserId)]),
            creator.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("Ungültiger Chattyp übergeben!", ex.Message);
    }

    [Fact]
    public async Task CreateChat_GroupchatDescriptionTooLongOrCreatorInUsersOrUnknownUser_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var member = CreateUser("Mia", "Schueler", UserRole.Student);
        db.User.AddRange(creator, member);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var actLongDesc = () => service.CreateChat(
            new ChatCreateDto("Gruppe", new string('x', 251), ChatType.Groupchat, [new(member.UserId)]),
            creator.UserId);
        var actCreatorInUsers = () => service.CreateChat(
            new ChatCreateDto("Gruppe", null, ChatType.Groupchat, [new(creator.UserId)]),
            creator.UserId);
        var actUnknownUser = () => service.CreateChat(
            new ChatCreateDto("Gruppe", null, ChatType.Groupchat, [new(Guid.NewGuid())]),
            creator.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actLongDesc);
        await Assert.ThrowsAsync<ArgumentException>(actCreatorInUsers);
        await Assert.ThrowsAsync<ArgumentException>(actUnknownUser);
    }

    [Fact]
    public async Task LeaveChat_NotMemberOrDisallowedChatTypeOrSystemArchived_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateUser("Max", "Eins");
        var user2 = CreateUser("Anna", "Zwei");
        var outsider = CreateUser("Tim", "Fremd");
        db.User.Add(outsider);
        var direct = await SeedChatAsync(db, ChatType.Direct, null, (user1, true), (user2, true));
        var group = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (user1, true));
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT", (user1, false));
        var archivedGroup = CreateChat(ChatType.Groupchat, "SystemArchiviert", isSystemArchived: true);
        db.Chat.Add(archivedGroup);
        db.UserChat.Add(CreateUserChat(user1, archivedGroup, isAdmin: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var actNotMember = () => service.LeaveChat(group.ChatId, outsider.UserId);
        var actDirect = () => service.LeaveChat(direct.ChatId, user1.UserId);
        var actClassGroup = () => service.LeaveChat(classGroup.ChatId, user1.UserId);
        var actSystemArchived = () => service.LeaveChat(archivedGroup.ChatId, user1.UserId);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNotMember);
        await Assert.ThrowsAsync<InvalidOperationException>(actDirect);
        await Assert.ThrowsAsync<InvalidOperationException>(actClassGroup);
        await Assert.ThrowsAsync<InvalidOperationException>(actSystemArchived);
    }

    [Fact]
    public async Task LeaveChat_PersonallyArchivedGroupchat_Succeeds()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var leavingMember = CreateUser("Max", "Geht");
        var remainingMember = CreateUser("Anna", "Bleibt");
        var chat = CreateChat(ChatType.Groupchat, "Archivierte Gruppe");
        db.User.AddRange(leavingMember, remainingMember);
        db.Chat.Add(chat);
        db.UserChat.AddRange(
            CreateUserChat(leavingMember, chat, isAdmin: false, isArchived: true),
            CreateUserChat(remainingMember, chat, isAdmin: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.LeaveChat(chat.ChatId, leavingMember.UserId);

        // Assert
        Assert.NotNull(result.LeaveMessage);
        Assert.Null(result.PromotionMessage);
        Assert.False(await db.UserChat.AnyAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == leavingMember.UserId));
    }

    [Fact]
    public async Task LeaveChat_NonAdminLeavesOrSecondAdminRemains_LeavesWithoutPromotion()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin1 = CreateUser("Max", "Admin1", UserRole.Employee);
        var admin2 = CreateUser("Eva", "Admin2", UserRole.Employee);
        var member = CreateUser("Tim", "Member");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin1, true), (admin2, true), (member, false));
        var service = CreateService(db);

        // Act
        var memberResult = await service.LeaveChat(chat.ChatId, member.UserId);
        var adminResult = await service.LeaveChat(chat.ChatId, admin1.UserId);

        // Assert
        Assert.NotNull(memberResult.LeaveMessage);
        Assert.Null(memberResult.PromotionMessage);
        Assert.Null(memberResult.NewAdminId);

        Assert.NotNull(adminResult.LeaveMessage);
        Assert.Null(adminResult.PromotionMessage);
        Assert.Null(adminResult.NewAdminId);
        Assert.Single(await db.UserChat.AsNoTracking().Where(uc => uc.ChatId == chat.ChatId).ToListAsync());
    }

    [Fact]
    public async Task LeaveChat_LastMember_DeletesChatMessagesAndAttachments()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Muster");
        var chat = CreateChat(ChatType.Groupchat, "Alleine");
        var otherChat = CreateChat(ChatType.Groupchat, "Bleibt");
        var message = CreateMessage(chat, member, "Letzte Nachricht");
        var otherMessage = CreateMessage(otherChat, member, "Andere Nachricht");
        var attachment = CreateAttachment(chat, member, message, "weg.pdf", "application/pdf", [1, 2]);
        var otherAttachment = CreateAttachment(otherChat, member, otherMessage, "bleibt.pdf", "application/pdf", [3, 4]);

        db.User.Add(member);
        db.Chat.AddRange(chat, otherChat);
        db.UserChat.AddRange(CreateUserChat(member, chat, isAdmin: true), CreateUserChat(member, otherChat, isAdmin: true));
        db.Message.AddRange(message, otherMessage);
        db.MessageAttachment.AddRange(attachment, otherAttachment);
        await db.SaveChangesAsync();

        chat.LastMessageId = message.MessageId;
        otherChat.LastMessageId = otherMessage.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);

        // Act
        var result = await service.LeaveChat(chat.ChatId, member.UserId);

        // Assert
        Assert.Null(result.LeaveMessage);
        Assert.Null(result.PromotionMessage);
        Assert.Null(result.NewAdminId);
        Assert.False(await db.Chat.AnyAsync(c => c.ChatId == chat.ChatId));
        Assert.False(await db.Message.AnyAsync(m => m.ChatId == chat.ChatId));
        Assert.False(await db.MessageAttachment.AnyAsync(a => a.ChatId == chat.ChatId));
        Assert.True(await db.Chat.AnyAsync(c => c.ChatId == otherChat.ChatId));
        Assert.True(await db.MessageAttachment.AnyAsync(a => a.AttachmentId == otherAttachment.AttachmentId));
    }

    [Fact]
    public async Task LeaveChat_LastAdminLeaves_PromotesNextMemberAndCreatesSystemMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Student);
        var studentMember = CreateUser("Anna", "Schueler", UserRole.Student);
        var employeeMember = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var chat = CreateChat(ChatType.Groupchat, "Gruppe");
        db.User.AddRange(admin, studentMember, employeeMember);
        db.Chat.Add(chat);
        db.UserChat.AddRange(
            CreateUserChat(admin, chat, true, DateTimeOffset.UtcNow.AddDays(-2)),
            CreateUserChat(studentMember, chat, false, DateTimeOffset.UtcNow.AddDays(-1)),
            CreateUserChat(employeeMember, chat, false, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.LeaveChat(chat.ChatId, admin.UserId);

        // Assert
        Assert.Equal("Max Admin hat die Gruppe verlassen.", result.LeaveMessage?.Content);
        Assert.Equal("Eva Lehrer wurde automatisch befördert.", result.PromotionMessage?.Content);
        Assert.Equal(employeeMember.UserId, result.NewAdminId);
        Assert.True((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == employeeMember.UserId)).IsAdmin);
    }

    [Fact]
    public async Task LeaveChat_LastAdminLeavesSameRoleRemaining_PromotesEarliestJoinedMember()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Student);
        var olderStudent = CreateUser("Anna", "Alt", UserRole.Student);
        var newerStudent = CreateUser("Tim", "Neu", UserRole.Student);
        var chat = CreateChat(ChatType.Groupchat, "Schuelergruppe");
        db.User.AddRange(admin, olderStudent, newerStudent);
        db.Chat.Add(chat);
        db.UserChat.AddRange(
            CreateUserChat(admin, chat, true, DateTimeOffset.UtcNow.AddDays(-3)),
            CreateUserChat(newerStudent, chat, false, DateTimeOffset.UtcNow.AddHours(-1)),
            CreateUserChat(olderStudent, chat, false, DateTimeOffset.UtcNow.AddDays(-2)));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.LeaveChat(chat.ChatId, admin.UserId);

        // Assert
        Assert.Equal(olderStudent.UserId, result.NewAdminId);
        Assert.True((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == olderStudent.UserId)).IsAdmin);
        Assert.False((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == newerStudent.UserId)).IsAdmin);
    }

    [Fact]
    public async Task RemoveUserFromChat_InvalidStateOrPermission_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var member = CreateUser("Anna", "Member");
        var target = CreateUser("Tim", "Target");
        var outsider = CreateUser("Otto", "Fremd");
        db.User.Add(outsider);
        var direct = await SeedChatAsync(db, ChatType.Direct, null, (admin, true), (member, true));
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT", (admin, true), (target, false));
        var group = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (member, false), (target, false));
        var archivedGroup = CreateChat(ChatType.Groupchat, "PersArchiviert");
        var sysArchivedGroup = CreateChat(ChatType.Groupchat, "SysArchiviert", isSystemArchived: true);
        db.Chat.AddRange(archivedGroup, sysArchivedGroup);
        db.UserChat.AddRange(
            CreateUserChat(admin, archivedGroup, isAdmin: true, isArchived: true),
            CreateUserChat(target, archivedGroup, isAdmin: false),
            CreateUserChat(admin, sysArchivedGroup, isAdmin: true),
            CreateUserChat(target, sysArchivedGroup, isAdmin: false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var actSelf = () => service.RemoveUserFromChat(group.ChatId, admin.UserId, admin.UserId);
        var actDirect = () => service.RemoveUserFromChat(direct.ChatId, member.UserId, admin.UserId);
        var actClassGroup = () => service.RemoveUserFromChat(classGroup.ChatId, target.UserId, admin.UserId);
        var actPersonallyArchived = () => service.RemoveUserFromChat(archivedGroup.ChatId, target.UserId, admin.UserId);
        var actSystemArchived = () => service.RemoveUserFromChat(sysArchivedGroup.ChatId, target.UserId, admin.UserId);
        var actNonAdmin = () => service.RemoveUserFromChat(group.ChatId, target.UserId, member.UserId);
        var actTargetNotMember = () => service.RemoveUserFromChat(group.ChatId, outsider.UserId, admin.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actSelf);
        await Assert.ThrowsAsync<InvalidOperationException>(actDirect);
        await Assert.ThrowsAsync<InvalidOperationException>(actClassGroup);
        await Assert.ThrowsAsync<InvalidOperationException>(actPersonallyArchived);
        await Assert.ThrowsAsync<InvalidOperationException>(actSystemArchived);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNonAdmin);
        await Assert.ThrowsAsync<ArgumentException>(actTargetNotMember);
    }

    [Fact]
    public async Task RemoveUserFromChat_ValidAdmin_RemovesUserAndCreatesSystemMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var target = CreateUser("Tim", "Target");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (target, false));
        var service = CreateService(db);

        // Act
        var result = await service.RemoveUserFromChat(chat.ChatId, target.UserId, admin.UserId);

        // Assert
        Assert.True(result.IsSystemMessage);
        Assert.Equal("Tim Target wurde von Max Admin aus der Gruppe entfernt.", result.Content);
        Assert.False(await db.UserChat.AnyAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == target.UserId));
    }

    [Fact]
    public async Task DeleteChat_NotAdminOrDisallowedChatTypeOrArchived_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var member = CreateUser("Anna", "Member");
        var outsider = CreateUser("Tim", "Fremd");
        db.User.Add(outsider);
        var direct = await SeedChatAsync(db, ChatType.Direct, null, (admin, true), (member, true));
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT", (admin, true));
        var group = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (member, false));
        var archivedGroup = CreateChat(ChatType.Groupchat, "PersArchiviert");
        var sysArchivedGroup = CreateChat(ChatType.Groupchat, "SysArchiviert", isSystemArchived: true);
        db.Chat.AddRange(archivedGroup, sysArchivedGroup);
        db.UserChat.AddRange(
            CreateUserChat(admin, archivedGroup, isAdmin: true, isArchived: true),
            CreateUserChat(admin, sysArchivedGroup, isAdmin: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var actOutsider = () => service.DeleteChat(group.ChatId, outsider.UserId);
        var actDirect = () => service.DeleteChat(direct.ChatId, admin.UserId);
        var actClassGroup = () => service.DeleteChat(classGroup.ChatId, admin.UserId);
        var actPersonallyArchived = () => service.DeleteChat(archivedGroup.ChatId, admin.UserId);
        var actSystemArchived = () => service.DeleteChat(sysArchivedGroup.ChatId, admin.UserId);
        var actNonAdmin = () => service.DeleteChat(group.ChatId, member.UserId);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actOutsider);
        await Assert.ThrowsAsync<InvalidOperationException>(actDirect);
        await Assert.ThrowsAsync<InvalidOperationException>(actClassGroup);
        await Assert.ThrowsAsync<InvalidOperationException>(actPersonallyArchived);
        await Assert.ThrowsAsync<InvalidOperationException>(actSystemArchived);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNonAdmin);
    }

    [Fact]
    public async Task DeleteChat_ValidAdmin_DeletesChatMessagesAndAttachments()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var chat = CreateChat(ChatType.Groupchat, "Löschen");
        var otherChat = CreateChat(ChatType.Groupchat, "Behalten");
        var msg = CreateMessage(chat, admin, "Zu löschen");
        var otherMsg = CreateMessage(otherChat, admin, "Bleibt");
        var attachment = CreateAttachment(chat, admin, msg, "a.png", "image/png", [1, 2]);
        var otherAttachment = CreateAttachment(otherChat, admin, otherMsg, "b.png", "image/png", [3, 4]);

        db.User.Add(admin);
        db.Chat.AddRange(chat, otherChat);
        db.UserChat.AddRange(CreateUserChat(admin, chat, isAdmin: true), CreateUserChat(admin, otherChat, isAdmin: true));
        db.Message.AddRange(msg, otherMsg);
        db.MessageAttachment.AddRange(attachment, otherAttachment);
        await db.SaveChangesAsync();

        chat.LastMessageId = msg.MessageId;
        otherChat.LastMessageId = otherMsg.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);

        // Act
        await service.DeleteChat(chat.ChatId, admin.UserId);

        // Assert
        Assert.False(await db.Chat.AnyAsync(c => c.ChatId == chat.ChatId));
        Assert.False(await db.Message.AnyAsync(m => m.ChatId == chat.ChatId));
        Assert.False(await db.MessageAttachment.AnyAsync(a => a.ChatId == chat.ChatId));
        Assert.True(await db.Chat.AnyAsync(c => c.ChatId == otherChat.ChatId));
        Assert.True(await db.MessageAttachment.AnyAsync(a => a.AttachmentId == otherAttachment.AttachmentId));
    }

    [Fact]
    public async Task PromoteUser_ValidAdmin_SetsIsAdminTrue()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var member = CreateUser("Anna", "Member");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (member, false));
        var service = CreateService(db);

        // Act
        var result = await service.PromoteUser(chat.ChatId, member.UserId, admin.UserId);

        // Assert
        Assert.True(result.IsSystemMessage);
        Assert.Equal("Anna Member wurde von Max Admin befördert.", result.Content);
        Assert.True((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == member.UserId)).IsAdmin);
    }

    [Fact]
    public async Task PromoteUser_AlreadyAdminOrNonAdminSender_ThrowsException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin1 = CreateUser("Max", "Admin1", UserRole.Employee);
        var admin2 = CreateUser("Eva", "Admin2", UserRole.Employee);
        var nonAdmin = CreateUser("Tim", "User");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin1, true), (admin2, true), (nonAdmin, false));
        var service = CreateService(db);

        // Act
        var actNonAdmin = () => service.PromoteUser(chat.ChatId, admin2.UserId, nonAdmin.UserId);
        var actAlreadyAdmin = () => service.PromoteUser(chat.ChatId, admin2.UserId, admin1.UserId);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNonAdmin);
        await Assert.ThrowsAsync<ArgumentException>(actAlreadyAdmin);
    }

    [Fact]
    public async Task PromoteUser_SelfOrDisallowedChatOrArchivedOrUnknownTarget_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var member = CreateUser("Anna", "Member");
        var outsider = CreateUser("Otto", "Fremd");
        db.User.Add(outsider);
        var direct = await SeedChatAsync(db, ChatType.Direct, null, (admin, true), (member, false));
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT", (admin, true), (member, false));
        var group = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (member, false));
        var archivedGroup = CreateChat(ChatType.Groupchat, "Archiviert");
        db.Chat.Add(archivedGroup);
        db.UserChat.AddRange(
            CreateUserChat(admin, archivedGroup, isAdmin: true, isArchived: true),
            CreateUserChat(member, archivedGroup, isAdmin: false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => service.PromoteUser(group.ChatId, admin.UserId, admin.UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PromoteUser(group.ChatId, outsider.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PromoteUser(direct.ChatId, member.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PromoteUser(classGroup.ChatId, member.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PromoteUser(archivedGroup.ChatId, member.UserId, admin.UserId));
    }

    [Fact]
    public async Task DemoteUser_ValidAdmin_SetsIsAdminFalse()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var otherAdmin = CreateUser("Anna", "Admin2");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (otherAdmin, true));
        var service = CreateService(db);

        // Act
        var result = await service.DemoteUser(chat.ChatId, otherAdmin.UserId, admin.UserId);

        // Assert
        Assert.True(result.IsSystemMessage);
        Assert.Equal("Anna Admin2 wurde von Max Admin degradiert.", result.Content);
        Assert.False((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == otherAdmin.UserId)).IsAdmin);
    }

    [Fact]
    public async Task DemoteUser_NotAdminOrNonAdminSender_ThrowsException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var nonAdmin = CreateUser("Tim", "User");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (nonAdmin, false));
        var service = CreateService(db);

        // Act
        var actNonAdmin = () => service.DemoteUser(chat.ChatId, admin.UserId, nonAdmin.UserId);
        var actNotAdmin = () => service.DemoteUser(chat.ChatId, nonAdmin.UserId, admin.UserId);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNonAdmin);
        await Assert.ThrowsAsync<ArgumentException>(actNotAdmin);
    }

    [Fact]
    public async Task DemoteUser_SelfOrDisallowedChatOrArchivedOrUnknownTarget_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var otherAdmin = CreateUser("Anna", "Admin2");
        var outsider = CreateUser("Otto", "Fremd");
        db.User.Add(outsider);
        var direct = await SeedChatAsync(db, ChatType.Direct, null, (admin, true), (otherAdmin, true));
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT", (admin, true), (otherAdmin, true));
        var group = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (otherAdmin, true));
        var archivedGroup = CreateChat(ChatType.Groupchat, "Archiviert");
        db.Chat.Add(archivedGroup);
        db.UserChat.AddRange(
            CreateUserChat(admin, archivedGroup, isAdmin: true, isArchived: true),
            CreateUserChat(otherAdmin, archivedGroup, isAdmin: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => service.DemoteUser(group.ChatId, admin.UserId, admin.UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.DemoteUser(group.ChatId, outsider.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DemoteUser(direct.ChatId, otherAdmin.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DemoteUser(classGroup.ChatId, otherAdmin.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DemoteUser(archivedGroup.ChatId, otherAdmin.UserId, admin.UserId));
    }

    [Fact]
    public async Task AddUsersToChat_EmptyListOrSelfOrNonAdmin_ThrowsException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var nonAdmin = CreateUser("Tim", "User");
        var candidate = CreateUser("Mia", "Neu");
        db.User.Add(candidate);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (nonAdmin, false));
        var service = CreateService(db);

        // Act
        var actEmpty = () => service.AddUsersToChat(new ChatUsersAddDto([]), chat.ChatId, admin.UserId);
        var actSelf = () => service.AddUsersToChat(new ChatUsersAddDto([admin.UserId]), chat.ChatId, admin.UserId);
        var actNonAdmin = () => service.AddUsersToChat(new ChatUsersAddDto([candidate.UserId]), chat.ChatId, nonAdmin.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actEmpty);
        await Assert.ThrowsAsync<ArgumentException>(actSelf);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNonAdmin);
    }

    [Fact]
    public async Task AddUsersToChat_ValidAdmin_AddsUsersAndCreatesSystemMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class4A = new Class { ClassId = Guid.NewGuid(), ClassName = "4AHIT" };
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var newStudent = CreateUser("Anna", "Neu", UserRole.Student, class4A);
        var newEmployee = CreateUser("Eva", "Lehrer", UserRole.Employee);
        db.Class.Add(class4A);
        db.User.AddRange(newStudent, newEmployee);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true));
        var service = CreateService(db);

        // Act
        var result = await service.AddUsersToChat(new ChatUsersAddDto([newStudent.UserId, newEmployee.UserId]), chat.ChatId, admin.UserId);

        // Assert
        Assert.Equal(2, result.Count);
        var studentAdded = Assert.Single(result, r => r.AddedUser.UserId == newStudent.UserId);
        Assert.False(studentAdded.AddedUser.IsAdmin);
        Assert.Equal("4AHIT", studentAdded.AddedUser.ClassName);
        var employeeAdded = Assert.Single(result, r => r.AddedUser.UserId == newEmployee.UserId);
        Assert.False(employeeAdded.AddedUser.IsAdmin);
        Assert.Equal(3, await db.UserChat.CountAsync(uc => uc.ChatId == chat.ChatId));
    }

    [Fact]
    public async Task AddUsersToChat_DuplicateUserIds_AddsEachUserOnce()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var candidate = CreateUser("Anna", "Neu", UserRole.Student);
        db.User.Add(candidate);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true));
        var service = CreateService(db);

        // Act
        var result = await service.AddUsersToChat(new ChatUsersAddDto([candidate.UserId, candidate.UserId]), chat.ChatId, admin.UserId);

        // Assert
        Assert.Single(result);
        Assert.Equal(2, await db.UserChat.CountAsync(uc => uc.ChatId == chat.ChatId));
    }

    [Fact]
    public async Task AddUsersToChat_StudentAddsEmployeeOrExceedsLimit_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var studentAdmin = CreateUser("Max", "Admin", UserRole.Student);
        var employee = CreateUser("Eva", "Lehrer", UserRole.Employee);
        db.User.Add(employee);
        var smallChat = await SeedChatAsync(db, ChatType.Groupchat, "Klein", (studentAdmin, true));

        var fullChatUsers = Enumerable.Range(0, 49).Select(i => CreateUser($"S{i}", "Member")).ToArray();
        db.User.AddRange(fullChatUsers);
        var fullMembers = fullChatUsers.Select(u => (u, false)).Prepend((studentAdmin, true)).ToArray();
        var fullChat = await SeedChatAsync(db, ChatType.Groupchat, "Voll", fullMembers);
        var extraStudent = CreateUser("Noch", "Einer", UserRole.Student);
        db.User.Add(extraStudent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);

        // Act
        var actTeacher = () => service.AddUsersToChat(new ChatUsersAddDto([employee.UserId]), smallChat.ChatId, studentAdmin.UserId);
        var actFull = () => service.AddUsersToChat(new ChatUsersAddDto([extraStudent.UserId]), fullChat.ChatId, studentAdmin.UserId);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actTeacher);
        await Assert.ThrowsAsync<InvalidOperationException>(actFull);
    }

    [Fact]
    public async Task AddUsersToChat_DisallowedChatTypeOrArchivedOrAlreadyMemberOrUnknownUser_ThrowsExpectedException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Max", "Admin", UserRole.Employee);
        var existingMember = CreateUser("Anna", "Mitglied");
        var candidate = CreateUser("Tim", "Kandidat");
        db.User.Add(candidate);
        var direct = await SeedChatAsync(db, ChatType.Direct, null, (admin, true), (existingMember, true));
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT", (admin, true));
        var group = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true), (existingMember, false));
        var archivedGroup = CreateChat(ChatType.Groupchat, "Archiviert");
        db.Chat.Add(archivedGroup);
        db.UserChat.Add(CreateUserChat(admin, archivedGroup, isAdmin: true, isArchived: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddUsersToChat(new ChatUsersAddDto([candidate.UserId]), direct.ChatId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddUsersToChat(new ChatUsersAddDto([candidate.UserId]), classGroup.ChatId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddUsersToChat(new ChatUsersAddDto([candidate.UserId]), archivedGroup.ChatId, admin.UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddUsersToChat(new ChatUsersAddDto([existingMember.UserId]), group.ChatId, admin.UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddUsersToChat(new ChatUsersAddDto([Guid.NewGuid()]), group.ChatId, admin.UserId));
    }

    [Fact]
    public async Task UploadAttachment_EmptyFileOrNotMember_ThrowsException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var outsider = CreateUser("Eva", "Fremd");
        db.User.Add(outsider);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);
        using var emptyStream = new MemoryStream();
        using var dataStream = new MemoryStream([1, 2, 3]);

        // Act
        var actEmpty = () => service.UploadAttachment(chat.ChatId, member.UserId, emptyStream, "leer.txt", "text/plain", 0);
        var actNotMember = () => service.UploadAttachment(chat.ChatId, outsider.UserId, dataStream, "test.txt", "text/plain", 3);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actEmpty);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNotMember);
    }

    [Fact]
    public async Task UploadAttachment_TooLargeOrTooLongFileName_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);
        using var stream = new MemoryStream([1, 2, 3]);
        var longName = new string('a', 256) + ".txt";

        // Act
        var actTooLarge = () => service.UploadAttachment(chat.ChatId, member.UserId, stream, "gross.bin", "application/octet-stream", (10 * 1024 * 1024) + 1);
        var actLongName = () => service.UploadAttachment(chat.ChatId, member.UserId, stream, longName, "text/plain", 3);

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(actTooLarge);
        await Assert.ThrowsAsync<ArgumentException>(actLongName);
    }

    [Fact]
    public async Task UploadAttachment_EmptyContentType_UsesOctetStreamFallback()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);
        using var stream = new MemoryStream([1, 2, 3]);

        // Act
        var result = await service.UploadAttachment(chat.ChatId, member.UserId, stream, "datei.bin", "   ", 3);

        // Assert
        Assert.Equal("application/octet-stream", result.ContentType);
    }

    [Fact]
    public async Task UploadAttachment_ValidFile_SavesAttachmentWithChatIdAndUserId()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);
        byte[] content = [10, 20, 30, 40];
        using var stream = new MemoryStream(content);

        // Act
        var result = await service.UploadAttachment(chat.ChatId, member.UserId, stream, "test.pdf", "application/pdf", 4);

        // Assert
        Assert.Equal("test.pdf", result.FileName);
        Assert.Equal(4, result.FileSize);
        Assert.Equal("application/pdf", result.ContentType);
        var persisted = await db.MessageAttachment.AsNoTracking().SingleAsync(a => a.AttachmentId == result.AttachmentId);
        Assert.Equal(chat.ChatId, persisted.ChatId);
        Assert.Equal(member.UserId, persisted.UserId);
        Assert.Equal(content, persisted.Data);
    }

    [Fact]
    public async Task GetAttachment_NotMemberOrNotFound_ThrowsException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var outsider = CreateUser("Eva", "Fremd");
        db.User.Add(outsider);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);

        // Act
        var actNotMember = () => service.GetAttachment(chat.ChatId, Guid.NewGuid(), outsider.UserId);
        var actNotFound = () => service.GetAttachment(chat.ChatId, Guid.NewGuid(), member.UserId);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(actNotMember);
        await Assert.ThrowsAsync<KeyNotFoundException>(actNotFound);
    }

    [Fact]
    public async Task GetAttachment_ValidMember_ReturnsAttachmentFileDto()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        byte[] data = [7, 8, 9];
        var attachment = CreateAttachment(chat, member, null, "bericht.pdf", "application/pdf", data);
        db.MessageAttachment.Add(attachment);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var result = await service.GetAttachment(chat.ChatId, attachment.AttachmentId, member.UserId);

        // Assert
        Assert.Equal("bericht.pdf", result.FileName);
        Assert.Equal("application/pdf", result.ContentType);
        Assert.Equal(data, result.Data);
    }

    [Fact]
    public async Task UploadAttachment_ArchivedOrSystemArchivedChat_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var personallyArchived = CreateChat(ChatType.Groupchat, "PersArchiviert");
        var systemArchived = CreateChat(ChatType.ClassGroup, "5AHIT 2025/2026", isSystemArchived: true);
        db.User.Add(member);
        db.Chat.AddRange(personallyArchived, systemArchived);
        db.UserChat.AddRange(
            CreateUserChat(member, personallyArchived, isArchived: true),
            CreateUserChat(member, systemArchived, isArchived: false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);
        using var stream1 = new MemoryStream([1, 2, 3]);
        using var stream2 = new MemoryStream([1, 2, 3]);

        // Act
        var actPersonal = () => service.UploadAttachment(personallyArchived.ChatId, member.UserId, stream1, "a.txt", "text/plain", 3);
        var actSystem = () => service.UploadAttachment(systemArchived.ChatId, member.UserId, stream2, "b.txt", "text/plain", 3);

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(actPersonal);
        await Assert.ThrowsAsync<InvalidOperationException>(actSystem);
    }

    [Fact]
    public async Task UploadAttachment_ActiveClassGroup_Succeeds()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateUser("Max", "Schueler");
        var classGroup = await SeedChatAsync(db, ChatType.ClassGroup, "5AHIT 2026/2027", (student, false));
        var service = CreateService(db);
        using var stream = new MemoryStream([1, 2, 3]);

        // Act
        var result = await service.UploadAttachment(classGroup.ChatId, student.UserId, stream, "hausuebung.pdf", "application/pdf", 3);

        // Assert
        Assert.Equal("hausuebung.pdf", result.FileName);
        Assert.Equal(1, await db.MessageAttachment.CountAsync());
    }

    [Fact]
    public async Task GetAttachment_ArchivedAndSystemArchivedChat_StillReturnsAttachment()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var archivedGroup = CreateChat(ChatType.Groupchat, "PersArchiv");
        var systemArchivedClass = CreateChat(ChatType.ClassGroup, "5AHIT 2025/2026", isSystemArchived: true);
        var att1 = CreateAttachment(archivedGroup, member, null, "eins.txt", "text/plain", [1]);
        var att2 = CreateAttachment(systemArchivedClass, member, null, "zwei.txt", "text/plain", [2]);
        db.User.Add(member);
        db.Chat.AddRange(archivedGroup, systemArchivedClass);
        db.UserChat.AddRange(
            CreateUserChat(member, archivedGroup, isArchived: true),
            CreateUserChat(member, systemArchivedClass, isArchived: false));
        db.MessageAttachment.AddRange(att1, att2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var res1 = await service.GetAttachment(archivedGroup.ChatId, att1.AttachmentId, member.UserId);
        var res2 = await service.GetAttachment(systemArchivedClass.ChatId, att2.AttachmentId, member.UserId);

        // Assert
        Assert.Equal("eins.txt", res1.FileName);
        Assert.Equal("zwei.txt", res2.FileName);
    }

    [Fact]
    public async Task GetAttachment_AttachmentFromOtherChat_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat1 = CreateChat(ChatType.Groupchat, "Chat 1");
        var chat2 = CreateChat(ChatType.Groupchat, "Chat 2");
        var attInChat2 = CreateAttachment(chat2, member, null, "fremd.txt", "text/plain", [1]);
        db.User.Add(member);
        db.Chat.AddRange(chat1, chat2);
        db.UserChat.AddRange(CreateUserChat(member, chat1), CreateUserChat(member, chat2));
        db.MessageAttachment.Add(attInChat2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var act = () => service.GetAttachment(chat1.ChatId, attInChat2.AttachmentId, member.UserId);

        // Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(act);
    }

    [Theory]
    [InlineData(ChatType.Direct)]
    [InlineData(ChatType.Groupchat)]
    [InlineData(ChatType.ClassGroup)]
    public async Task ArchiveChat_ArchivesAndUnarchivesOnlyForSender(ChatType chatType)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Max", "Sender");
        var other = CreateUser("Anna", "Andere");
        var chat = await SeedChatAsync(db, chatType, chatType == ChatType.Direct ? null : "Test", (sender, true), (other, false));
        var service = CreateService(db);

        // Act
        await service.ArchiveChat(chat.ChatId, sender.UserId, archive: true);
        db.ChangeTracker.Clear();

        // Assert archived only for sender
        Assert.True((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == sender.UserId)).IsArchived);
        Assert.False((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == other.UserId)).IsArchived);

        // Act unarchive
        await service.ArchiveChat(chat.ChatId, sender.UserId, archive: false);
        db.ChangeTracker.Clear();

        // Assert unarchived
        Assert.False((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == sender.UserId)).IsArchived);
    }

    [Fact]
    public async Task ArchiveChat_AlreadyInTargetState_IsIdempotent()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Max", "Sender");
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (sender, true));
        var service = CreateService(db);

        // Act
        await service.ArchiveChat(chat.ChatId, sender.UserId, archive: false);
        await service.ArchiveChat(chat.ChatId, sender.UserId, archive: true);
        await service.ArchiveChat(chat.ChatId, sender.UserId, archive: true);

        // Assert
        Assert.True((await db.UserChat.AsNoTracking().SingleAsync(uc => uc.ChatId == chat.ChatId && uc.UserId == sender.UserId)).IsArchived);
    }

    [Fact]
    public async Task ArchiveChat_NotMember_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var outsider = CreateUser("Eva", "Fremd");
        db.User.Add(outsider);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (member, true));
        var service = CreateService(db);

        // Act
        var act = () => service.ArchiveChat(chat.ChatId, outsider.UserId, archive: true);

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
    }

    [Fact]
    public async Task ArchiveChat_SystemArchivedChat_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser("Max", "Mitglied");
        var chat = CreateChat(ChatType.ClassGroup, "5AHIT 2025/2026", isSystemArchived: true);
        db.User.Add(member);
        db.Chat.Add(chat);
        db.UserChat.Add(CreateUserChat(member, chat));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act
        var act = () => service.ArchiveChat(chat.ChatId, member.UserId, archive: true);

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("Dieser Chat wurde vom System archiviert und ist schreibgeschützt!", ex.Message);
    }

    [Fact]
    public async Task AddUsersToChat_ValidUsers_CreatesExpectedSystemMessageContent()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Eva", "Lehrer", UserRole.Employee);
        var addedStudent = CreateUser("Max", "Neu", UserRole.Student);
        db.User.Add(addedStudent);
        var chat = await SeedChatAsync(db, ChatType.Groupchat, "Gruppe", (admin, true));
        var service = CreateService(db);

        // Act
        var result = await service.AddUsersToChat(new ChatUsersAddDto([addedStudent.UserId]), chat.ChatId, admin.UserId);

        // Assert
        var item = Assert.Single(result);
        Assert.Equal("Max Neu wurde von Eva Lehrer hinzugefügt.", item.SystemMessage.Content);
    }

    [Fact]
    public async Task SystemArchivedChat_PromoteDemoteAddUsersAndUnarchive_ThrowInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateUser("Eva", "Admin", UserRole.Employee);
        var member = CreateUser("Max", "Mitglied", UserRole.Student);
        var adminMember = CreateUser("Tim", "CoAdmin", UserRole.Student);
        var candidate = CreateUser("Lisa", "Kandidat", UserRole.Student);
        db.User.AddRange(admin, member, adminMember, candidate);

        var chat = CreateChat(ChatType.Groupchat, "SystemArchiviert", isSystemArchived: true);
        db.Chat.Add(chat);
        db.UserChat.AddRange(
            CreateUserChat(admin, chat, isAdmin: true),
            CreateUserChat(member, chat, isAdmin: false),
            CreateUserChat(adminMember, chat, isAdmin: true));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = CreateService(db);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PromoteUser(chat.ChatId, member.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DemoteUser(chat.ChatId, adminMember.UserId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddUsersToChat(new ChatUsersAddDto([candidate.UserId]), chat.ChatId, admin.UserId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ArchiveChat(chat.ChatId, admin.UserId, archive: false));
    }

    [Fact]
    public async Task GetChatAndGetChats_LastMessageWithTextAndAttachments_PrefersTextOverAttachmentSummary()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateUser("Max", "Sender");
        var chatWithTextAndAtt = CreateChat(ChatType.Groupchat, "TextUndAnhang");
        var chatWithTwoAttsOnly = CreateChat(ChatType.Groupchat, "NurAnhaenge");
        var msg1 = CreateMessage(chatWithTextAndAtt, sender, "Siehe Bild!");
        var msg2 = CreateMessage(chatWithTwoAttsOnly, sender, "");
        var att1 = CreateAttachment(chatWithTextAndAtt, sender, msg1, "a.png", "image/png", [1]);
        var att2 = CreateAttachment(chatWithTwoAttsOnly, sender, msg2, "b.png", "image/png", [2]);
        var att3 = CreateAttachment(chatWithTwoAttsOnly, sender, msg2, "c.png", "image/png", [3]);

        db.User.Add(sender);
        db.Chat.AddRange(chatWithTextAndAtt, chatWithTwoAttsOnly);
        db.UserChat.AddRange(CreateUserChat(sender, chatWithTextAndAtt), CreateUserChat(sender, chatWithTwoAttsOnly));
        db.Message.AddRange(msg1, msg2);
        db.MessageAttachment.AddRange(att1, att2, att3);
        await db.SaveChangesAsync();
        chatWithTextAndAtt.LastMessageId = msg1.MessageId;
        chatWithTwoAttsOnly.LastMessageId = msg2.MessageId;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);

        // Act
        var single = await service.GetChat(chatWithTextAndAtt.ChatId, sender.UserId);
        var list = await service.GetChats(sender.UserId);

        // Assert
        Assert.Equal("Siehe Bild!", single.LastMessageContent);
        Assert.Equal("Siehe Bild!", list.Single(c => c.ChatId == chatWithTextAndAtt.ChatId).LastMessageContent);
        Assert.Equal("2 Anhänge", list.Single(c => c.ChatId == chatWithTwoAttsOnly.ChatId).LastMessageContent);
    }

    [Fact]
    public async Task CreateChat_WhenSystemMessageThrows_RollsBackTransactionAndThrowsExpectedMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var creator = CreateUser("Max", "Ersteller");
        var other = CreateUser("Anna", "Partner");
        db.User.AddRange(creator, other);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var failingMessageService = new Mock<IMessageService>();
        var rootEx = new InvalidOperationException("DB-Fehler beim Systemhinweis");
        failingMessageService
            .Setup(m => m.CreateSystemMessage(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(rootEx);

        var service = new ChatService(db, failingMessageService.Object, new UserService(db));

        // Act
        var act = () => service.CreateChat(new ChatCreateDto("Gruppe", null, ChatType.Groupchat, [new(other.UserId)]), creator.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<Exception>(act);
        Assert.Equal("Unerwarteter Fehler beim Speichern des Chats!", ex.Message);
        Assert.Equal(0, await db.Chat.CountAsync());
    }
}