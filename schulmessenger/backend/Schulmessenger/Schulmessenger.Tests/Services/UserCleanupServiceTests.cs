using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für die Bereinigung ausgetretener Benutzer und die Löschquoten-Sicherheitsgrenze im UserCleanupService.
/// </summary>
public class UserCleanupServiceTests
{
    private static int _userCounter;

    private readonly Mock<ILdapService> _ldapServiceMock = new();
    private readonly Mock<ILogger<UserCleanupService>> _loggerMock = new();

    private UserCleanupService CreateService(TestSchulmessengerDbContext db) =>
        new(db, _ldapServiceMock.Object, _loggerMock.Object);

    private static User CreateStudent(string firstName, string lastName, Class? studentClass = null)
    {
        var userId = Guid.NewGuid();
        return new User
        {
            UserId = userId,
            Username = $"s{Interlocked.Increment(ref _userCounter)}",
            FirstName = firstName,
            LastName = lastName,
            Role = UserRole.Student,
            Student = new Student
            {
                UserId = userId,
                ClassId = studentClass?.ClassId,
                Class = studentClass
            }
        };
    }

    private static User CreateEmployee(string firstName, string lastName)
    {
        var userId = Guid.NewGuid();
        return new User
        {
            UserId = userId,
            Username = $"e{Interlocked.Increment(ref _userCounter)}",
            FirstName = firstName,
            LastName = lastName,
            Role = UserRole.Employee,
            Employee = new Employee { UserId = userId }
        };
    }

    private static User CreateAdministrator(string firstName, string lastName)
    {
        return new User
        {
            UserId = Guid.NewGuid(),
            Username = $"a{Interlocked.Increment(ref _userCounter)}",
            FirstName = firstName,
            LastName = lastName,
            Role = UserRole.Administrator
        };
    }

    [Fact]
    public async Task CleanupDeletedUsers_LdapReturnsEmptySet_LogsErrorAndDeletesNoUsers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateStudent("Max", "Muster");
        var user2 = CreateEmployee("Eva", "Lehrer");
        db.User.AddRange(user1, user2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([]);

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(0, deletedCount);
        Assert.Equal(2, await db.User.CountAsync());
        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task CleanupDeletedUsers_EmptyDatabase_CompletesWithoutError()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([Guid.NewGuid()]);

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(0, deletedCount);
        Assert.Equal(0, await db.User.CountAsync());
    }

    [Fact]
    public async Task CleanupDeletedUsers_AllUsersStillActiveInLdap_DeletesNoUsers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user1 = CreateStudent("Max", "Muster");
        var user2 = CreateEmployee("Eva", "Lehrer");
        db.User.AddRange(user1, user2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([user1.UserId, user2.UserId]);

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(0, deletedCount);
        Assert.Equal(2, await db.User.CountAsync());
    }

    [Fact]
    public async Task CleanupDeletedUsers_InactiveUsersExist_DeletesInactiveUsersCascadesRelationsAndPreservesMessagesAndAttachments()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var schoolClass = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var activeStudent = CreateStudent("Anna", "Aktiv", schoolClass);
        var inactiveStudent = CreateStudent("Tom", "Inaktiv", schoolClass);
        var inactiveEmployee = CreateEmployee("Karl", "Ehemalig");

        var chat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Groupchat,
            Name = "Schulchat"
        };

        var msgActive = new Message
        {
            MessageId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            SenderId = activeStudent.UserId,
            Content = "Ich bleibe"
        };
        var msgInactiveStudent = new Message
        {
            MessageId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            SenderId = inactiveStudent.UserId,
            Content = "Nachricht von ehemaligem Schüler"
        };
        var msgInactiveEmployee = new Message
        {
            MessageId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            SenderId = inactiveEmployee.UserId,
            Content = "Nachricht von ehemaligem Lehrer"
        };

        var attActive = new MessageAttachment
        {
            AttachmentId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            UserId = activeStudent.UserId,
            MessageId = msgActive.MessageId,
            FileName = "aktiv.txt",
            FileSize = 1,
            ContentType = "text/plain",
            Data = [1],
            CreatedAt = DateTimeOffset.UtcNow
        };
        var attInactive = new MessageAttachment
        {
            AttachmentId = Guid.NewGuid(),
            ChatId = chat.ChatId,
            UserId = inactiveStudent.UserId,
            MessageId = msgInactiveStudent.MessageId,
            FileName = "alt.txt",
            FileSize = 1,
            ContentType = "text/plain",
            Data = [2],
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Class.Add(schoolClass);
        db.User.AddRange(activeStudent, inactiveStudent, inactiveEmployee);
        db.Chat.Add(chat);
        db.UserChat.AddRange(
            new UserChat { UserId = activeStudent.UserId, ChatId = chat.ChatId, IsAdmin = true },
            new UserChat { UserId = inactiveStudent.UserId, ChatId = chat.ChatId, IsAdmin = false },
            new UserChat { UserId = inactiveEmployee.UserId, ChatId = chat.ChatId, IsAdmin = false });
        db.RefreshToken.AddRange(
            new RefreshToken { Token = "tok-active", UserId = activeStudent.UserId, ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) },
            new RefreshToken { Token = "tok-inact-s", UserId = inactiveStudent.UserId, ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) },
            new RefreshToken { Token = "tok-inact-e", UserId = inactiveEmployee.UserId, ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) });
        db.Message.AddRange(msgActive, msgInactiveStudent, msgInactiveEmployee);
        db.MessageAttachment.AddRange(attActive, attInactive);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([activeStudent.UserId]);

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();
        db.ChangeTracker.Clear();

        // Assert
        Assert.Equal(2, deletedCount);
        var remainingUser = await db.User.AsNoTracking().SingleAsync();
        Assert.Equal(activeStudent.UserId, remainingUser.UserId);

        var remainingStudent = await db.Student.AsNoTracking().SingleAsync();
        Assert.Equal(activeStudent.UserId, remainingStudent.UserId);
        Assert.Equal(0, await db.Employee.CountAsync());
        Assert.Equal(1, await db.Class.CountAsync());

        var remainingToken = await db.RefreshToken.AsNoTracking().SingleAsync();
        Assert.Equal(activeStudent.UserId, remainingToken.UserId);

        var remainingUserChat = await db.UserChat.AsNoTracking().SingleAsync();
        Assert.Equal(activeStudent.UserId, remainingUserChat.UserId);

        var messages = await db.Message.AsNoTracking().ToListAsync();
        Assert.Equal(3, messages.Count);
        Assert.Equal(activeStudent.UserId, messages.Single(m => m.MessageId == msgActive.MessageId).SenderId);
        Assert.Null(messages.Single(m => m.MessageId == msgInactiveStudent.MessageId).SenderId);
        Assert.Null(messages.Single(m => m.MessageId == msgInactiveEmployee.MessageId).SenderId);

        var attachments = await db.MessageAttachment.AsNoTracking().ToListAsync();
        Assert.Equal(2, attachments.Count);
        Assert.Equal(activeStudent.UserId, attachments.Single(a => a.AttachmentId == attActive.AttachmentId).UserId);
        Assert.Null(attachments.Single(a => a.AttachmentId == attInactive.AttachmentId).UserId);
    }

    [Fact]
    public async Task CleanupDeletedUsers_TenOrFewerUsersAbove35PercentRatio_StillDeletesInactiveUsers()
    {
        // Arrange: 12 User, davon 10 inaktiv (83 % > 35 %, aber Anzahl 10 ist nicht > 10)
        await using var db = TestDbContextFactory.Create();
        var activeUsers = Enumerable.Range(0, 2).Select(i => CreateStudent($"Aktiv{i}", "User")).ToList();
        var inactiveUsers = Enumerable.Range(0, 10).Select(i => CreateStudent($"Alt{i}", "User")).ToList();
        db.User.AddRange(activeUsers);
        db.User.AddRange(inactiveUsers);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns(activeUsers.Select(u => u.UserId).ToHashSet());

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(10, deletedCount);
        var remainingIds = await db.User.AsNoTracking().Select(u => u.UserId).ToListAsync();
        Assert.Equal(2, remainingIds.Count);
        Assert.All(activeUsers, u => Assert.Contains(u.UserId, remainingIds));
    }

    [Fact]
    public async Task CleanupDeletedUsers_MoreThan10UsersAtExact35PercentRatio_StillDeletesInactiveUsers()
    {
        // Arrange: 40 User, davon 14 inaktiv (14 > 10, aber 14 / 40 = 0.35 ist nicht > 0.35)
        await using var db = TestDbContextFactory.Create();
        var activeUsers = Enumerable.Range(0, 26).Select(i => CreateStudent($"Aktiv{i}", "User")).ToList();
        var inactiveUsers = Enumerable.Range(0, 14).Select(i => CreateStudent($"Alt{i}", "User")).ToList();
        db.User.AddRange(activeUsers);
        db.User.AddRange(inactiveUsers);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns(activeUsers.Select(u => u.UserId).ToHashSet());

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(14, deletedCount);
        Assert.Equal(26, await db.User.CountAsync());
    }

    [Fact]
    public async Task CleanupDeletedUsers_MoreThan10UsersAbove35PercentRatio_AbortsLogsErrorAndDeletesNoUsers()
    {
        // Arrange: 20 User, davon 11 inaktiv (11 > 10 UND 11 / 20 = 0.55 > 0.35 -> Safety-Abbruch)
        await using var db = TestDbContextFactory.Create();
        var activeUsers = Enumerable.Range(0, 9).Select(i => CreateStudent($"Aktiv{i}", "User")).ToList();
        var inactiveUsers = Enumerable.Range(0, 11).Select(i => CreateStudent($"Alt{i}", "User")).ToList();
        db.User.AddRange(activeUsers);
        db.User.AddRange(inactiveUsers);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns(activeUsers.Select(u => u.UserId).ToHashSet());

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(0, deletedCount);
        Assert.Equal(20, await db.User.CountAsync());
        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task CleanupDeletedUsers_ExcludesAdministratorsFromDeletionAndReturnsOnlyDeletedNonAdminCount()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateAdministrator("System", "Admin");
        var activeStudent = CreateStudent("Anna", "Aktiv");
        var inactiveStudent = CreateStudent("Tom", "Inaktiv");
        db.User.AddRange(admin, activeStudent, inactiveStudent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([activeStudent.UserId]);

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(1, deletedCount);
        var remainingIds = await db.User.AsNoTracking().Select(u => u.UserId).ToListAsync();
        Assert.Equal(2, remainingIds.Count);
        Assert.Contains(admin.UserId, remainingIds);
        Assert.Contains(activeStudent.UserId, remainingIds);
        Assert.DoesNotContain(inactiveStudent.UserId, remainingIds);
    }

    [Fact]
    public async Task CleanupDeletedUsers_OnlyAdministratorsInDatabase_ReturnsZeroAndDeletesNoUsers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateAdministrator("System", "Admin");
        db.User.Add(admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([Guid.NewGuid()]);

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert
        Assert.Equal(0, deletedCount);
        var remainingUser = await db.User.AsNoTracking().SingleAsync();
        Assert.Equal(admin.UserId, remainingUser.UserId);
    }

    [Fact]
    public async Task CleanupDeletedUsers_AdministratorsDoNotCountTowardSafetyRatio()
    {
        // Arrange: 15 Admins + 9 aktive + 11 inaktive Nicht-Admins
        // Ratio unter Nicht-Admins = 11 / 20 = 55 % > 35 % (mit Admins wären es 11 / 35 = 31,4 %, hier prüft man zusätzlich dass Admins nicht gelöscht/mitgezählt werden)
        await using var db = TestDbContextFactory.Create();
        var admins = Enumerable.Range(0, 15).Select(i => CreateAdministrator($"Admin{i}", "User")).ToList();
        var activeUsers = Enumerable.Range(0, 9).Select(i => CreateStudent($"Aktiv{i}", "User")).ToList();
        var inactiveUsers = Enumerable.Range(0, 11).Select(i => CreateStudent($"Alt{i}", "User")).ToList();
        db.User.AddRange(admins);
        db.User.AddRange(activeUsers);
        db.User.AddRange(inactiveUsers);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns(activeUsers.Select(u => u.UserId).ToHashSet());

        var service = CreateService(db);

        // Act
        var deletedCount = await service.CleanupDeletedUsers();

        // Assert: Wenn Admins mitgezählt worden wären: 11 / 35 = 31,4 % <= 35 % (dann wäre gelöscht worden!).
        // Da Admins ausgeschlossen sind: 11 / 20 = 55 % > 35 % -> Abbruch!
        Assert.Equal(0, deletedCount);
        Assert.Equal(35, await db.User.CountAsync());
    }

    [Fact]
    public async Task CleanupDeletedUsers_ForwardsCancellationTokenToLdapService()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        using var cts = new CancellationTokenSource();
        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(cts.Token))
            .Returns([]);

        var service = CreateService(db);

        // Act
        await service.CleanupDeletedUsers(cts.Token);

        // Assert
        _ldapServiceMock.Verify(l => l.GetAllActiveObjectGuids(cts.Token), Times.Once);
    }
}