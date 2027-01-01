using Microsoft.EntityFrameworkCore;
using Moq;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für Tagesstatistiken, verwaiste Anhänge und inaktive Benutzer im AdminService.
/// </summary>
public class AdminServiceTests
{
    private static int _userCounter;

    private readonly Mock<IUserCleanupService> _userCleanupServiceMock = new();
    private readonly Mock<IClassGroupSyncService> _classGroupSyncServiceMock = new();
    private readonly Mock<ILdapService> _ldapServiceMock = new();

    private AdminService CreateService(TestSchulmessengerDbContext db, TimeProvider? timeProvider = null) =>
        new(
            db,
            _userCleanupServiceMock.Object,
            _classGroupSyncServiceMock.Object,
            _ldapServiceMock.Object,
            timeProvider ?? new TestTimeProvider(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero)));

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

    private static User CreateAdministrator(string firstName = "System", string lastName = "Admin")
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

    private static Chat CreateChat(string name = "Testchat") => new()
    {
        ChatId = Guid.NewGuid(),
        ChatType = ChatType.Groupchat,
        Name = name
    };

    private static Message CreateMessage(Guid chatId, DateTimeOffset sentAt, Guid? senderId = null, string content = "Hallo") =>
        new()
        {
            MessageId = Guid.NewGuid(),
            ChatId = chatId,
            SenderId = senderId,
            Content = content,
            SentAt = sentAt
        };

    private static MessageAttachment CreateAttachment(
        Guid chatId,
        DateTimeOffset createdAt,
        Guid? messageId = null,
        string fileName = "datei.txt",
        long fileSize = 100,
        string contentType = "text/plain") =>
        new()
        {
            AttachmentId = Guid.NewGuid(),
            ChatId = chatId,
            MessageId = messageId,
            FileName = fileName,
            FileSize = fileSize,
            ContentType = contentType,
            Data = [1, 2, 3],
            CreatedAt = createdAt
        };

    [Fact]
    public async Task GetAdminStats_ComputesMessagesTodayTotalUsersOrphanedFilesAndInactiveUsersCorrectly()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var berlinTz = GetBerlinOrCentralEuropeanTimeZone();
        // 14.12.2026 12:00 UTC = 13:00 CET (+01:00); Tagesgrenzen lokal: 13.12 23:00 UTC bis 14.12 23:00 UTC
        var nowUtc = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new TestTimeProvider(nowUtc, berlinTz);

        var activeStudent = CreateStudent("Anna", "Aktiv");
        var inactiveEmployee = CreateEmployee("Karl", "Inaktiv");
        var admin = CreateAdministrator();

        var chat = CreateChat();
        var msgYesterdayEnd = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 12, 13, 22, 59, 59, TimeSpan.Zero), activeStudent.UserId);
        var msgTodayStart = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero), activeStudent.UserId);
        var msgTodayNoon = CreateMessage(chat.ChatId, nowUtc, activeStudent.UserId);
        var msgTomorrowStart = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 12, 14, 23, 0, 0, TimeSpan.Zero), activeStudent.UserId);

        var cutoff = nowUtc - TimeSpan.FromHours(1);
        var orphanedOld1 = CreateAttachment(chat.ChatId, cutoff.AddSeconds(-1), messageId: null, fileName: "old1.pdf", fileSize: 1_500_000_000L);
        var orphanedOld2 = CreateAttachment(chat.ChatId, cutoff.AddHours(-2), messageId: null, fileName: "old2.pdf", fileSize: 1_500_000_000L);
        var orphanedExactCutoff = CreateAttachment(chat.ChatId, cutoff, messageId: null, fileName: "exact.pdf", fileSize: 500);
        var orphanedRecent = CreateAttachment(chat.ChatId, cutoff.AddMinutes(30), messageId: null, fileName: "recent.pdf", fileSize: 500);
        var linkedOld = CreateAttachment(chat.ChatId, cutoff.AddHours(-5), messageId: msgTodayNoon.MessageId, fileName: "linked.pdf", fileSize: 500);

        db.User.AddRange(activeStudent, inactiveEmployee, admin);
        db.Chat.Add(chat);
        db.Message.AddRange(msgYesterdayEnd, msgTodayStart, msgTodayNoon, msgTomorrowStart);
        db.MessageAttachment.AddRange(orphanedOld1, orphanedOld2, orphanedExactCutoff, orphanedRecent, linkedOld);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([activeStudent.UserId]);

        var service = CreateService(db, timeProvider);

        // Act
        var stats = await service.GetAdminStats();

        // Assert
        Assert.Equal(2, stats.MessagesToday);
        Assert.Equal(4, stats.MessagesTotal);
        Assert.Equal(2, stats.UsersTotal); // Admin nicht mitgezählt
        Assert.Equal(2, stats.OrphanedFiles);
        Assert.Equal(3_000_000_000L, stats.OrphanedFilesSize); // Prüft auch long-Summierung > int.MaxValue
        Assert.Equal(1, stats.InactiveUsers); // Nur inactiveEmployee; Admin zählt nicht als inaktiv
    }

    [Fact]
    public async Task GetAdminStats_OnDaylightSavingTransitionDay_CountsExactLocalDayBoundaries()
    {
        // Arrange: 29.03.2026 ist Sommerzeit-Umstellung in Deutschland (00:00 CET = 28.03 23:00 UTC, 24:00 CEST = 29.03 22:00 UTC)
        await using var db = TestDbContextFactory.Create();
        var berlinTz = GetBerlinOrCentralEuropeanTimeZone();
        var nowUtc = new DateTimeOffset(2026, 3, 29, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new TestTimeProvider(nowUtc, berlinTz);

        var chat = CreateChat();
        var beforeStart = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 3, 28, 22, 59, 59, TimeSpan.Zero));
        var exactStart = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 3, 28, 23, 0, 0, TimeSpan.Zero));
        var justBeforeEnd = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 3, 29, 21, 59, 59, TimeSpan.Zero));
        var exactEnd = CreateMessage(chat.ChatId, new DateTimeOffset(2026, 3, 29, 22, 0, 0, TimeSpan.Zero));

        db.Chat.Add(chat);
        db.Message.AddRange(beforeStart, exactStart, justBeforeEnd, exactEnd);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([Guid.NewGuid()]);

        var service = CreateService(db, timeProvider);

        // Act
        var stats = await service.GetAdminStats();

        // Assert
        Assert.Equal(2, stats.MessagesToday);
        Assert.Equal(4, stats.MessagesTotal);
    }

    [Fact]
    public async Task GetAdminStats_WhenLdapReturnsEmptySet_ReturnsNullForInactiveUsers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateStudent("Anna", "Aktiv");
        db.User.Add(student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([]);

        var service = CreateService(db);

        // Act
        var stats = await service.GetAdminStats();

        // Assert
        Assert.Equal(1, stats.UsersTotal);
        Assert.Null(stats.InactiveUsers);
    }

    [Fact]
    public async Task GetAdminStats_WhenLdapThrowsException_ReturnsNullForInactiveUsers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateStudent("Anna", "Aktiv");
        db.User.Add(student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("LDAP nicht erreichbar"));

        var service = CreateService(db);

        // Act
        var stats = await service.GetAdminStats();

        // Assert
        Assert.Equal(1, stats.UsersTotal);
        Assert.Null(stats.InactiveUsers);
    }

    [Fact]
    public async Task GetAdminStats_EmptyDatabase_ReturnsZeros()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([Guid.NewGuid()]);

        var service = CreateService(db);

        // Act
        var stats = await service.GetAdminStats();

        // Assert
        Assert.Equal(new AdminStats(0, 0, 0, 0, 0, 0), stats);
    }

    [Fact]
    public async Task GetOrphanedMessageAttachments_ReturnsOnlyUnlinkedAttachmentsOlderThanOneHour()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var nowUtc = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new TestTimeProvider(nowUtc);
        var cutoff = nowUtc - TimeSpan.FromHours(1);

        var chat = CreateChat();
        var message = CreateMessage(chat.ChatId, nowUtc.AddHours(-2));

        var orphanedOld = CreateAttachment(chat.ChatId, cutoff.AddSeconds(-1), null, "verwaist.pdf", 2048, "application/pdf");
        var orphanedExactCutoff = CreateAttachment(chat.ChatId, cutoff, null, "grenze.png", 1024, "image/png");
        var orphanedNew = CreateAttachment(chat.ChatId, cutoff.AddMinutes(10), null, "frisch.jpg", 512, "image/jpeg");
        var linkedOld = CreateAttachment(chat.ChatId, cutoff.AddHours(-3), message.MessageId, "verknuepft.txt", 4096, "text/plain");

        db.Chat.Add(chat);
        db.Message.Add(message);
        db.MessageAttachment.AddRange(orphanedOld, orphanedExactCutoff, orphanedNew, linkedOld);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db, timeProvider);

        // Act
        var result = await service.GetOrphanedMessageAttachments();

        // Assert
        var single = Assert.Single(result);
        Assert.Equal(
            new MessageAttachmentDto(orphanedOld.AttachmentId, "verwaist.pdf", 2048, "application/pdf"),
            single);
    }

    [Fact]
    public async Task GetOrphanedMessageAttachments_NoMatchingAttachments_ReturnsEmptyCollection()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var nowUtc = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new TestTimeProvider(nowUtc);
        var chat = CreateChat();
        db.Chat.Add(chat);
        db.MessageAttachment.Add(CreateAttachment(chat.ChatId, nowUtc.AddMinutes(-30), null));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db, timeProvider);

        // Act
        var result = await service.GetOrphanedMessageAttachments();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task DeleteOrphanedMessageAttachments_DeletesOnlyUnlinkedAttachmentsOlderThanOneHourAndReturnsCount()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var nowUtc = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new TestTimeProvider(nowUtc);
        var cutoff = nowUtc - TimeSpan.FromHours(1);

        var chat = CreateChat();
        var message = CreateMessage(chat.ChatId, nowUtc.AddHours(-2));

        var orphanedOld1 = CreateAttachment(chat.ChatId, cutoff.AddSeconds(-1), null, "alt1.pdf");
        var orphanedOld2 = CreateAttachment(chat.ChatId, cutoff.AddDays(-1), null, "alt2.pdf");
        var orphanedExactCutoff = CreateAttachment(chat.ChatId, cutoff, null, "grenze.pdf");
        var orphanedNew = CreateAttachment(chat.ChatId, cutoff.AddMinutes(5), null, "neu.pdf");
        var linkedOld = CreateAttachment(chat.ChatId, cutoff.AddHours(-5), message.MessageId, "verknuepft.pdf");

        db.Chat.Add(chat);
        db.Message.Add(message);
        db.MessageAttachment.AddRange(orphanedOld1, orphanedOld2, orphanedExactCutoff, orphanedNew, linkedOld);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db, timeProvider);

        // Act
        var deletedCount = await service.DeleteOrphanedMessageAttachments();
        db.ChangeTracker.Clear();

        // Assert
        Assert.Equal(2, deletedCount);
        var remainingIds = await db.MessageAttachment.AsNoTracking().Select(a => a.AttachmentId).ToListAsync();
        Assert.Equal(3, remainingIds.Count);
        Assert.DoesNotContain(orphanedOld1.AttachmentId, remainingIds);
        Assert.DoesNotContain(orphanedOld2.AttachmentId, remainingIds);
        Assert.Contains(orphanedExactCutoff.AttachmentId, remainingIds);
        Assert.Contains(orphanedNew.AttachmentId, remainingIds);
        Assert.Contains(linkedOld.AttachmentId, remainingIds);
    }

    [Fact]
    public async Task DeleteOrphanedMessageAttachments_NoneMatching_ReturnsZeroAndKeepsExistingAttachments()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var nowUtc = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new TestTimeProvider(nowUtc);

        var chat = CreateChat();
        var message = CreateMessage(chat.ChatId, nowUtc.AddHours(-2));
        var linkedOld = CreateAttachment(chat.ChatId, nowUtc.AddHours(-3), message.MessageId);
        var orphanedNew = CreateAttachment(chat.ChatId, nowUtc.AddMinutes(-15), null);

        db.Chat.Add(chat);
        db.Message.Add(message);
        db.MessageAttachment.AddRange(linkedOld, orphanedNew);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db, timeProvider);

        // Act
        var deletedCount = await service.DeleteOrphanedMessageAttachments();

        // Assert
        Assert.Equal(0, deletedCount);
        Assert.Equal(2, await db.MessageAttachment.CountAsync());
    }

    [Fact]
    public async Task GetInactiveUsers_WhenLdapReturnsEmptySet_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([]);

        var service = CreateService(db);

        // Act
        var act = () => service.GetInactiveUsers();

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("LDAP hat 0 aktive User geliefert!", ex.Message);
    }

    [Fact]
    public async Task GetInactiveUsers_ReturnsInactiveNonAdminUsersWithClassNameOrNull()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class5A = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var activeStudent = CreateStudent("Anna", "Aktiv", class5A);
        var inactiveStudentWithClass = CreateStudent("Tom", "Inaktiv", class5A);
        var inactiveStudentWithoutClass = CreateStudent("Lukas", "OhneKlasse");
        var inactiveEmployee = CreateEmployee("Karl", "Ehemalig");
        var admin = CreateAdministrator("System", "Admin");

        db.Class.Add(class5A);
        db.User.AddRange(activeStudent, inactiveStudentWithClass, inactiveStudentWithoutClass, inactiveEmployee, admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([activeStudent.UserId]);

        var service = CreateService(db);

        // Act
        var result = await service.GetInactiveUsers();

        // Assert
        Assert.Equal(3, result.Count);
        Assert.Contains(new UserDto(inactiveStudentWithClass.UserId, "Tom", "Inaktiv", UserRole.Student, "5AHIT"), result);
        Assert.Contains(new UserDto(inactiveStudentWithoutClass.UserId, "Lukas", "OhneKlasse", UserRole.Student, null), result);
        Assert.Contains(new UserDto(inactiveEmployee.UserId, "Karl", "Ehemalig", UserRole.Employee, null), result);
        Assert.DoesNotContain(result, u => u.UserId == activeStudent.UserId);
        Assert.DoesNotContain(result, u => u.UserId == admin.UserId);
    }

    [Fact]
    public async Task GetInactiveUsers_AllNonAdminUsersActive_ReturnsEmptyCollection()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var activeStudent = CreateStudent("Anna", "Aktiv");
        var admin = CreateAdministrator();
        db.User.AddRange(activeStudent, admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock
            .Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>()))
            .Returns([activeStudent.UserId]);

        var service = CreateService(db);

        // Act
        var result = await service.GetInactiveUsers();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task DeleteInactiveUsers_DelegatesToUserCleanupServiceAndReturnsDeletedCount()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        using var cts = new CancellationTokenSource();
        _userCleanupServiceMock
            .Setup(u => u.CleanupDeletedUsers(cts.Token))
            .ReturnsAsync(7);

        var service = CreateService(db);

        // Act
        var result = await service.DeleteInactiveUsers(cts.Token);

        // Assert
        Assert.Equal(7, result);
        _userCleanupServiceMock.Verify(u => u.CleanupDeletedUsers(cts.Token), Times.Once);
    }

    [Fact]
    public async Task SyncClassGroups_DelegatesToClassGroupSyncServiceAndReturnsResult()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        using var cts = new CancellationTokenSource();
        var expectedResult = new ClassGroupSyncResultDto(
            [],
            [],
            new AdminClassGroupSyncResultDto([], [], [new ClassDto(Guid.NewGuid(), "BFS25")]));

        _classGroupSyncServiceMock
            .Setup(c => c.SyncClassGroups(cts.Token))
            .ReturnsAsync(expectedResult);

        var service = CreateService(db);

        // Act
        var result = await service.SyncClassGroups(cts.Token);

        // Assert
        Assert.Same(expectedResult, result);
        _classGroupSyncServiceMock.Verify(c => c.SyncClassGroups(cts.Token), Times.Once);
    }

    [Fact]
    public async Task GetAdminStats_AutumnDaylightSavingTransition_Uses25HourLocalDayBoundaries()
    {
        // Arrange: 25.10.2026 CEST -> CET (00:00 CEST = 24.10 22:00 UTC bis 26.10 00:00 CET = 25.10 23:00 UTC)
        await using var db = TestDbContextFactory.Create();
        var berlinTz = GetBerlinOrCentralEuropeanTimeZone();
        var timeProvider = new TestTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero), berlinTz);

        var chat = new Chat { ChatId = Guid.NewGuid(), ChatType = ChatType.Groupchat, Name = "Test" };
        db.Chat.Add(chat);

        var startOfDayUtc = new DateTimeOffset(2026, 10, 24, 22, 0, 0, TimeSpan.Zero);
        var endOfDayUtc = new DateTimeOffset(2026, 10, 25, 23, 0, 0, TimeSpan.Zero);

        db.Message.AddRange(
            new Message { MessageId = Guid.NewGuid(), ChatId = chat.ChatId, Content = "Davor", SentAt = startOfDayUtc.AddSeconds(-1) },
            new Message { MessageId = Guid.NewGuid(), ChatId = chat.ChatId, Content = "Start", SentAt = startOfDayUtc },
            new Message { MessageId = Guid.NewGuid(), ChatId = chat.ChatId, Content = "Ende", SentAt = endOfDayUtc.AddSeconds(-1) },
            new Message { MessageId = Guid.NewGuid(), ChatId = chat.ChatId, Content = "Danach", SentAt = endOfDayUtc });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _ldapServiceMock.Setup(l => l.GetAllActiveObjectGuids(It.IsAny<CancellationToken>())).Returns([]);
        var service = CreateService(db, timeProvider);

        // Act
        var stats = await service.GetAdminStats();

        // Assert
        Assert.Equal(2, stats.MessagesToday);
        Assert.Equal(4, stats.MessagesTotal);
    }
}