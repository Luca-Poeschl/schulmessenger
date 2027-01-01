using Microsoft.EntityFrameworkCore;
using Moq;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für die jährliche Klassengruppen-Archivierung und Schülerzuordnung beim Login im ClassGroupSyncService.
/// </summary>
public class ClassGroupSyncServiceTests
{
    private static int _userCounter;

    private readonly Mock<IKlaTappService> _klaTappServiceMock = new();

    private static DateTimeOffset DefaultSchoolTime =>
        new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero); // Schuljahr 2026/2027

    private ClassGroupSyncService CreateService(
        TestSchulmessengerDbContext db,
        TimeProvider? timeProvider = null,
        IMessageService? messageService = null) =>
        new(
            db,
            timeProvider ?? new TestTimeProvider(DefaultSchoolTime),
            _klaTappServiceMock.Object,
            messageService ?? new MessageService(db));

    private static User CreateStudentUser(string firstName, string lastName, Class? studentClass = null)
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

    private static User CreateEmployeeUser(string firstName, string lastName)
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyncClassGroups_EmptyOrWhitespaceClassesFromKlaTapp_ThrowsInvalidOperationException(
        bool includeWhitespaceClass)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        IReadOnlyCollection<KlaTappClassDto> klaTappClasses = includeWhitespaceClass
            ? [new(1, "   ", "")]
            : [];

        _klaTappServiceMock
            .Setup(k => k.GetActiveClasses(It.IsAny<CancellationToken>()))
            .ReturnsAsync(klaTappClasses);

        var service = CreateService(db);

        // Act
        var act = () => service.SyncClassGroups();

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("KlaTappService hat keine aktiven Klassen!", ex.Message);
    }

    [Fact]
    public async Task SyncClassGroups_CreatesMissingClassesAndClassGroupsWithSystemMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var existingClass = new Class { ClassId = Guid.NewGuid(), ClassName = "BFS25" };
        db.Class.Add(existingClass);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _klaTappServiceMock
            .Setup(k => k.GetActiveClasses(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new(1, "  bfs25  ", "BFS 25"),
                new(2, "BFS25", "BFS 25 Dup"),
                new(3, "fs25", "FS 25"),
                new(4, "   ", "Leer")
            ]);

        var service = CreateService(db);

        // Act
        var result = await service.SyncClassGroups();

        // Assert
        var classes = await db.Class.AsNoTracking().ToListAsync();
        Assert.Equal(2, classes.Count);
        Assert.Contains(classes, c => c.ClassName == "BFS25");
        Assert.Contains(classes, c => c.ClassName == "FS25");

        var chats = await db.Chat.AsNoTracking().ToListAsync();
        Assert.Equal(2, chats.Count);
        Assert.All(chats, chat =>
        {
            Assert.Equal(ChatType.ClassGroup, chat.ChatType);
            Assert.Equal("2026/2027", chat.SchoolYear);
            Assert.False(chat.IsSystemArchived);
            Assert.NotNull(chat.LastMessageId);
        });
        Assert.Contains(chats, c => c.Name == "BFS25 2026/2027");
        Assert.Contains(chats, c => c.Name == "FS25 2026/2027");

        Assert.Equal(2, result.SystemMessages.Count);
        Assert.Contains(result.SystemMessages, m => m.Content == "Klassengruppe BFS25 2026/2027 wurde automatisch erstellt.");
        Assert.Contains(result.SystemMessages, m => m.Content == "Klassengruppe FS25 2026/2027 wurde automatisch erstellt.");
        Assert.All(result.SystemMessages, m => Assert.True(m.IsSystemMessage));
        Assert.Empty(result.ArchivedChatIds);

        var createdClass = Assert.Single(result.AdminClassGroupSyncResultDto.CreatedClasses);
        Assert.Equal("FS25", createdClass.ClassName);
        Assert.Equal(2, result.AdminClassGroupSyncResultDto.CreatedClassGroups.Count);
        Assert.Contains(result.AdminClassGroupSyncResultDto.CreatedClassGroups, cg => cg.Name == "BFS25 2026/2027");
        Assert.Contains(result.AdminClassGroupSyncResultDto.CreatedClassGroups, cg => cg.Name == "FS25 2026/2027");
        Assert.Empty(result.AdminClassGroupSyncResultDto.ArchivedClassGroups);
    }

    [Fact]
    public async Task SyncClassGroups_AlreadySyncedForCurrentSchoolYear_IsIdempotentAndReturnsEmpty()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        _klaTappServiceMock
            .Setup(k => k.GetActiveClasses(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(1, "5AHIT", "5AHIT")]);

        var service = CreateService(db);
        var initialResult = await service.SyncClassGroups();
        Assert.Single(initialResult.SystemMessages);
        Assert.Empty(initialResult.ArchivedChatIds);
        db.ChangeTracker.Clear();

        // Act
        var secondRunResult = await service.SyncClassGroups();

        // Assert
        Assert.Empty(secondRunResult.SystemMessages);
        Assert.Empty(secondRunResult.ArchivedChatIds);
        Assert.Empty(secondRunResult.AdminClassGroupSyncResultDto.CreatedClasses);
        Assert.Empty(secondRunResult.AdminClassGroupSyncResultDto.CreatedClassGroups);
        Assert.Empty(secondRunResult.AdminClassGroupSyncResultDto.ArchivedClassGroups);
        Assert.Equal(1, await db.Class.CountAsync());
        Assert.Equal(1, await db.Chat.CountAsync());
        Assert.Equal(1, await db.Message.CountAsync());
    }

    [Fact]
    public async Task SyncClassGroups_ArchivesPreviousSchoolYearClassGroupsAndLeavesOtherChatsUntouched()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var classEntity = new Class { ClassId = Guid.NewGuid(), ClassName = "BFS25" };
        var previousYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = classEntity.ClassId,
            SchoolYear = "2025/2026",
            Name = "BFS25 2025/2026",
            IsSystemArchived = false
        };
        var alreadyArchivedChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = classEntity.ClassId,
            SchoolYear = "2024/2025",
            Name = "BFS25 2024/2025",
            IsSystemArchived = true
        };
        var currentYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = classEntity.ClassId,
            SchoolYear = "2026/2027",
            Name = "BFS25 2026/2027",
            IsSystemArchived = false
        };
        var normalGroup = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Groupchat,
            Name = "Projektgruppe",
            IsSystemArchived = false
        };
        var directChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Direct,
            IsSystemArchived = false
        };

        db.Class.Add(classEntity);
        db.Chat.AddRange(previousYearChat, alreadyArchivedChat, currentYearChat, normalGroup, directChat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _klaTappServiceMock
            .Setup(k => k.GetActiveClasses(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(1, "BFS25", "BFS 25")]);

        var service = CreateService(db);

        // Act
        var result = await service.SyncClassGroups();

        // Assert
        var singleMessage = Assert.Single(result.SystemMessages);
        Assert.Equal(singleMessage.ChatId, previousYearChat.ChatId);
        Assert.Equal("Diese Klassengruppe wurde zum Schuljahresende automatisch archiviert.", singleMessage.Content);
        Assert.Equal([previousYearChat.ChatId], result.ArchivedChatIds);

        var archivedGroup = Assert.Single(result.AdminClassGroupSyncResultDto.ArchivedClassGroups);
        Assert.Equal(new ChatOnSyncResultDto(previousYearChat.ChatId, "BFS25 2025/2026"), archivedGroup);
        Assert.Empty(result.AdminClassGroupSyncResultDto.CreatedClassGroups);
        Assert.Empty(result.AdminClassGroupSyncResultDto.CreatedClasses);

        var reloadedPrevious = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == previousYearChat.ChatId);
        var reloadedAlreadyArchived = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == alreadyArchivedChat.ChatId);
        var reloadedCurrent = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == currentYearChat.ChatId);
        var reloadedNormalGroup = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == normalGroup.ChatId);
        var reloadedDirect = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == directChat.ChatId);

        Assert.True(reloadedPrevious.IsSystemArchived);
        Assert.Equal(singleMessage.MessageId, reloadedPrevious.LastMessageId);
        Assert.True(reloadedAlreadyArchived.IsSystemArchived);
        Assert.Null(reloadedAlreadyArchived.LastMessageId);
        Assert.False(reloadedCurrent.IsSystemArchived);
        Assert.False(reloadedNormalGroup.IsSystemArchived);
        Assert.False(reloadedDirect.IsSystemArchived);
        Assert.Equal(1, await db.Message.CountAsync());
    }

    [Fact]
    public async Task SyncClassGroups_ArchivesOldAndCreatesNewInSameRun_ReturnsOnlyArchivedChatIdsInArchivedList()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "BFS24" };
        var oldChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2025/2026",
            Name = "BFS24 2025/2026",
            IsSystemArchived = false
        };
        db.Class.Add(oldClass);
        db.Chat.Add(oldChat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _klaTappServiceMock
            .Setup(k => k.GetActiveClasses(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(1, "BFS25", "BFS 25")]);

        var service = CreateService(db);

        // Act
        var result = await service.SyncClassGroups();

        // Assert
        var newChat = await db.Chat.AsNoTracking().SingleAsync(c => c.Name == "BFS25 2026/2027");
        Assert.Equal(2, result.SystemMessages.Count);
        Assert.Contains(result.SystemMessages, m => m.ChatId == oldChat.ChatId && m.Content == "Diese Klassengruppe wurde zum Schuljahresende automatisch archiviert.");
        Assert.Contains(result.SystemMessages, m => m.ChatId == newChat.ChatId && m.Content == "Klassengruppe BFS25 2026/2027 wurde automatisch erstellt.");
        Assert.Equal([oldChat.ChatId], result.ArchivedChatIds);
        Assert.DoesNotContain(newChat.ChatId, result.ArchivedChatIds);

        var archivedGroup = Assert.Single(result.AdminClassGroupSyncResultDto.ArchivedClassGroups);
        Assert.Equal(new ChatOnSyncResultDto(oldChat.ChatId, "BFS24 2025/2026"), archivedGroup);
        var createdGroup = Assert.Single(result.AdminClassGroupSyncResultDto.CreatedClassGroups);
        Assert.Equal(new ChatOnSyncResultDto(newChat.ChatId, "BFS25 2026/2027"), createdGroup);
        var createdClass = Assert.Single(result.AdminClassGroupSyncResultDto.CreatedClasses);
        Assert.Equal("BFS25", createdClass.ClassName);
    }

    [Fact]
    public async Task SyncClassGroups_WhenMessageServiceThrows_RollsBackTransaction()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "BFS24" };
        var oldChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2025/2026",
            Name = "BFS24 2025/2026",
            IsSystemArchived = false
        };
        db.Class.Add(oldClass);
        db.Chat.Add(oldChat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _klaTappServiceMock
            .Setup(k => k.GetActiveClasses(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(1, "BFS25", "BFS 25")]);

        var failingMessageService = new Mock<IMessageService>();
        failingMessageService
            .Setup(m => m.CreateSystemMessage(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB-Fehler bei Systemnachricht"));

        var service = CreateService(db, messageService: failingMessageService.Object);

        // Act
        var act = () => service.SyncClassGroups();

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(act);
        db.ChangeTracker.Clear();

        Assert.Equal(1, await db.Class.CountAsync());
        Assert.False(await db.Class.AnyAsync(c => c.ClassName == "BFS25"));
        Assert.Equal(1, await db.Chat.CountAsync());
        var persistedOldChat = await db.Chat.AsNoTracking().SingleAsync(c => c.ChatId == oldChat.ChatId);
        Assert.False(persistedOldChat.IsSystemArchived);
    }

    [Fact]
    public async Task SyncClassAndClassGroup_NewStudentWithNewClass_CreatesClassChatMembershipAndTwoPendingMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateStudentUser("Max", "Muster");
        db.User.Add(user);

        var service = CreateService(db);

        // Act
        var pendingMessages = (await service.SyncClassAndClassGroup(user, "  bfs25a  ", isNewUser: true)).ToList();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Assert
        var persistedClass = await db.Class.AsNoTracking().SingleAsync();
        Assert.Equal("BFS25A", persistedClass.ClassName);
        Assert.Equal(persistedClass.ClassId, user.Student!.ClassId);

        var createdChat = await db.Chat.AsNoTracking().SingleAsync();
        Assert.Equal(ChatType.ClassGroup, createdChat.ChatType);
        Assert.Equal(persistedClass.ClassId, createdChat.ClassId);
        Assert.Equal("2026/2027", createdChat.SchoolYear);
        Assert.Equal("BFS25A 2026/2027", createdChat.Name);

        var membership = await db.UserChat.AsNoTracking().SingleAsync();
        Assert.Equal(user.UserId, membership.UserId);
        Assert.Equal(createdChat.ChatId, membership.ChatId);
        Assert.False(membership.IsAdmin);

        Assert.Equal(2, pendingMessages.Count);
        Assert.Equal(new PendingSystemMessage(createdChat.ChatId, "Klassengruppe BFS25A 2026/2027 wurde automatisch erstellt."), pendingMessages[0]);
        Assert.Equal(new PendingSystemMessage(createdChat.ChatId, "Max Muster wurde automatisch hinzugefügt."), pendingMessages[1]);
    }

    [Fact]
    public async Task SyncClassAndClassGroup_NewStudentWithExistingClassAndChat_JoinsExistingChatWithSinglePendingMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var existingClass = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var existingChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = existingClass.ClassId,
            SchoolYear = "2026/2027",
            Name = "5AHIT 2026/2027"
        };
        db.Class.Add(existingClass);
        db.Chat.Add(existingChat);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var user = CreateStudentUser("Anna", "Neu");
        db.User.Add(user);
        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(user, "5ahit", isNewUser: true);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Assert
        Assert.Equal(1, await db.Class.CountAsync());
        Assert.Equal(1, await db.Chat.CountAsync());
        var membership = await db.UserChat.AsNoTracking().SingleAsync();
        Assert.Equal(existingChat.ChatId, membership.ChatId);
        Assert.Equal(user.UserId, membership.UserId);

        var msg = Assert.Single(pendingMessages);
        Assert.Equal(new PendingSystemMessage(existingChat.ChatId, "Anna Neu wurde automatisch hinzugefügt."), msg);
    }

    [Fact]
    public async Task SyncClassAndClassGroup_ExistingStudentSameClass_IsIdempotentAndReturnsEmpty()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class5A = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var classChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = class5A.ClassId,
            SchoolYear = "2026/2027",
            Name = "5AHIT 2026/2027"
        };
        var user = CreateStudentUser("Max", "Bleibt", class5A);

        db.Class.Add(class5A);
        db.Chat.Add(classChat);
        db.User.Add(user);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = classChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedUser = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync(u => u.UserId == user.UserId);

        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(trackedUser, "5AHIT", isNewUser: false);
        await db.SaveChangesAsync();

        // Assert
        Assert.Empty(pendingMessages);
        Assert.Equal(1, await db.UserChat.CountAsync());
    }

    [Fact]
    public async Task SyncClassAndClassGroup_ExistingStudentChangesClass_RemovesFromOldCurrentYearClassGroupAndKeepsArchivedAndGroupChats()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "4AHIT" };
        var archivedClass = new Class { ClassId = Guid.NewGuid(), ClassName = "3AHIT" };
        var oldCurrentYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2026/2027",
            Name = "4AHIT 2026/2027",
            IsSystemArchived = false
        };
        var archivedPreviousYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = archivedClass.ClassId,
            SchoolYear = "2025/2026",
            Name = "3AHIT 2025/2026",
            IsSystemArchived = true
        };
        var normalGroupChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Groupchat,
            Name = "Sportgruppe"
        };
        var user = CreateStudentUser("Lisa", "Wechsel", oldClass);

        db.Class.AddRange(oldClass, archivedClass);
        db.Chat.AddRange(oldCurrentYearChat, archivedPreviousYearChat, normalGroupChat);
        db.User.Add(user);
        db.UserChat.AddRange(
            new UserChat { UserId = user.UserId, ChatId = oldCurrentYearChat.ChatId },
            new UserChat { UserId = user.UserId, ChatId = archivedPreviousYearChat.ChatId },
            new UserChat { UserId = user.UserId, ChatId = normalGroupChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedUser = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync(u => u.UserId == user.UserId);

        var service = CreateService(db);

        // Act
        var pendingMessages = (await service.SyncClassAndClassGroup(trackedUser, "5AHIT", isNewUser: false)).ToList();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Assert
        var newChat = await db.Chat.AsNoTracking().SingleAsync(c => c.Name == "5AHIT 2026/2027");
        var memberships = await db.UserChat.AsNoTracking().Where(uc => uc.UserId == user.UserId).ToListAsync();

        Assert.DoesNotContain(memberships, m => m.ChatId == oldCurrentYearChat.ChatId);
        Assert.Contains(memberships, m => m.ChatId == archivedPreviousYearChat.ChatId);
        Assert.Contains(memberships, m => m.ChatId == normalGroupChat.ChatId);
        Assert.Contains(memberships, m => m.ChatId == newChat.ChatId);
        Assert.Equal(3, memberships.Count);

        var reloadedStudent = await db.Student.AsNoTracking().Include(s => s.Class).SingleAsync(s => s.UserId == user.UserId);
        Assert.Equal("5AHIT", reloadedStudent.Class?.ClassName);

        Assert.Equal(3, pendingMessages.Count);
        Assert.Contains(new PendingSystemMessage(oldCurrentYearChat.ChatId, "Lisa Wechsel wurde automatisch entfernt."), pendingMessages);
        Assert.Contains(new PendingSystemMessage(newChat.ChatId, "Klassengruppe 5AHIT 2026/2027 wurde automatisch erstellt."), pendingMessages);
        Assert.Contains(new PendingSystemMessage(newChat.ChatId, "Lisa Wechsel wurde automatisch hinzugefügt."), pendingMessages);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task SyncClassAndClassGroup_ExistingStudentWithNullOrWhitespaceClassName_ClearsClassAndRemovesCurrentYearMembership(
        string? rawClassName)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "4AHIT" };
        var oldChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2026/2027",
            Name = "4AHIT 2026/2027"
        };
        var user = CreateStudentUser("Tim", "Ohne", oldClass);

        db.Class.Add(oldClass);
        db.Chat.Add(oldChat);
        db.User.Add(user);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = oldChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedUser = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync(u => u.UserId == user.UserId);

        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(trackedUser, rawClassName, isNewUser: false);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Assert
        var reloadedStudent = await db.Student.AsNoTracking().SingleAsync(s => s.UserId == user.UserId);
        Assert.Null(reloadedStudent.ClassId);
        Assert.Empty(await db.UserChat.AsNoTracking().ToListAsync());

        var msg = Assert.Single(pendingMessages);
        Assert.Equal(new PendingSystemMessage(oldChat.ChatId, "Tim Ohne wurde automatisch entfernt."), msg);
    }

    [Fact]
    public async Task SyncClassAndClassGroup_NewAndExistingEmployee_NeverCreatesClassAndRemovesOldCurrentYearClassGroup()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);

        var newEmployee = CreateEmployeeUser("Eva", "Neu");
        db.User.Add(newEmployee);

        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "4AHIT" };
        var oldChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2026/2027",
            Name = "4AHIT 2026/2027"
        };
        var promotedEmployee = CreateEmployeeUser("Tom", "Wechsel");
        db.Class.Add(oldClass);
        db.Chat.Add(oldChat);
        db.User.Add(promotedEmployee);
        db.UserChat.Add(new UserChat { UserId = promotedEmployee.UserId, ChatId = oldChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedPromoted = await db.User
            .Include(u => u.Student)
            .Include(u => u.Employee)
            .SingleAsync(u => u.UserId == promotedEmployee.UserId);

        // Act
        var newEmployeeMessages = await service.SyncClassAndClassGroup(newEmployee, "5AHIT", isNewUser: true);
        var promotedMessages = await service.SyncClassAndClassGroup(trackedPromoted, "5AHIT", isNewUser: false);
        await db.SaveChangesAsync();

        // Assert
        Assert.Empty(newEmployeeMessages);
        var removedMsg = Assert.Single(promotedMessages);
        Assert.Equal(new PendingSystemMessage(oldChat.ChatId, "Tom Wechsel wurde automatisch entfernt."), removedMsg);
        Assert.Equal(1, await db.Class.CountAsync());
        Assert.Equal(1, await db.Chat.CountAsync());
        Assert.Empty(await db.UserChat.ToListAsync());
    }

    [Fact]
    public async Task SyncClassAndClassGroup_ExistingStudentAlreadyInSystemArchivedCurrentYearClassGroup_DoesNotThrowDuplicateMembershipOnSave()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class5A = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var archivedCurrentYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = class5A.ClassId,
            SchoolYear = "2026/2027",
            Name = "5AHIT 2026/2027",
            IsSystemArchived = true
        };
        var user = CreateStudentUser("Mia", "Archiviert", class5A);

        db.Class.Add(class5A);
        db.Chat.Add(archivedCurrentYearChat);
        db.User.Add(user);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = archivedCurrentYearChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedUser = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync(u => u.UserId == user.UserId);

        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(trackedUser, "5AHIT", isNewUser: false);
        await db.SaveChangesAsync();

        // Assert
        Assert.Empty(pendingMessages);
        Assert.Equal(1, await db.UserChat.CountAsync(uc => uc.UserId == user.UserId));
    }

    [Fact]
    public async Task SyncClassAndClassGroup_SchoolYearRolloverSameClass_KeepsArchivedPreviousYearAndJoinsNewYear()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class5A = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var oldYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = class5A.ClassId,
            SchoolYear = "2025/2026",
            Name = "5AHIT 2025/2026",
            IsSystemArchived = true
        };
        var newYearChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = class5A.ClassId,
            SchoolYear = "2026/2027",
            Name = "5AHIT 2026/2027",
            IsSystemArchived = false
        };
        var user = CreateStudentUser("Max", "Rollover", class5A);

        db.Class.Add(class5A);
        db.Chat.AddRange(oldYearChat, newYearChat);
        db.User.Add(user);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = oldYearChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var trackedUser = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync(u => u.UserId == user.UserId);
        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(trackedUser, "5AHIT", isNewUser: false);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Assert
        var memberships = await db.UserChat.AsNoTracking().Where(uc => uc.UserId == user.UserId).ToListAsync();
        Assert.Equal(2, memberships.Count);
        Assert.Contains(memberships, uc => uc.ChatId == oldYearChat.ChatId);
        Assert.Contains(memberships, uc => uc.ChatId == newYearChat.ChatId);
        var msg = Assert.Single(pendingMessages);
        Assert.Equal(new PendingSystemMessage(newYearChat.ChatId, "Max Rollover wurde automatisch hinzugefügt."), msg);
    }

    [Fact]
    public async Task SyncClassAndClassGroup_Administrator_NeverCreatesClassOrJoinsClassGroup()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = new User
        {
            UserId = Guid.NewGuid(),
            Username = $"adm{Interlocked.Increment(ref _userCounter)}",
            FirstName = "System",
            LastName = "Admin",
            Role = UserRole.Administrator
        };
        db.User.Add(admin);
        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(admin, "5AHIT", isNewUser: true);
        await db.SaveChangesAsync();

        // Assert
        Assert.Empty(pendingMessages);
        Assert.Equal(0, await db.Class.CountAsync());
        Assert.Equal(0, await db.Chat.CountAsync());
        Assert.Equal(0, await db.UserChat.CountAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task SyncClassAndClassGroup_NewStudentWithNullOrWhitespaceClassName_CreatesNoClassOrGroup(
        string? rawClassName)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateStudentUser("Tim", "Neu");
        db.User.Add(student);
        var service = CreateService(db);

        // Act
        var pendingMessages = await service.SyncClassAndClassGroup(student, rawClassName, isNewUser: true);
        await db.SaveChangesAsync();

        // Assert
        Assert.Empty(pendingMessages);
        Assert.Null(student.Student!.ClassId);
        Assert.Equal(0, await db.Class.CountAsync());
        Assert.Equal(0, await db.Chat.CountAsync());
    }
}