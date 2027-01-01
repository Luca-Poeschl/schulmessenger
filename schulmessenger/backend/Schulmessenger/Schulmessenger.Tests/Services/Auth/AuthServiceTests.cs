using Microsoft.EntityFrameworkCore;
using Moq;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models.Auth;
using Schulmessenger.Application.Services;
using Schulmessenger.Application.Services.Auth;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services.Auth;

/// <summary>
/// Unit-Tests für Login, Token-Refresh, Rollenwechsel und Klassensynchronisation im AuthService.
/// </summary>
public class AuthServiceTests
{
    private readonly Mock<ILdapService> _ldapServiceMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IKlaTappService> _klaTappServiceMock = new();

    private static DateTimeOffset DefaultSchoolTime =>
        new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero); // Schuljahr 2026/2027

    private AuthService CreateService(
        TestSchulmessengerDbContext db,
        TimeProvider? timeProvider = null,
        IClassGroupSyncService? classGroupSyncService = null,
        IMessageService? messageService = null)
    {
        var msgService = messageService ?? new MessageService(db);
        var syncService = classGroupSyncService ?? new ClassGroupSyncService(
            db,
            timeProvider ?? new TestTimeProvider(DefaultSchoolTime),
            _klaTappServiceMock.Object,
            msgService);

        return new AuthService(
            _ldapServiceMock.Object,
            _tokenServiceMock.Object,
            db,
            syncService,
            msgService);
    }

    [Fact]
    public async Task Login_WhenLdapAuthenticationFails_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);

        _ldapServiceMock
            .Setup(l => l.Authenticate("max", "falsch"))
            .Returns(new LdapUserResultDto(false, null, null, null, null, null, "Ungültige Anmeldedaten!"));

        // Act
        var act = () => service.Login(new LoginRequestDto("max", "falsch"));

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("Ungültige Anmeldedaten!", ex.Message);
        Assert.Equal(0, await db.User.CountAsync());
        Assert.Equal(0, await db.RefreshToken.CountAsync());
    }

    [Fact]
    public async Task Login_WhenLdapReturnsSuccessWithoutRole_ThrowsUnauthorizedAccessExceptionWithFallbackMessage()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);

        _ldapServiceMock
            .Setup(l => l.Authenticate("max", "pw123"))
            .Returns(new LdapUserResultDto(true, Guid.NewGuid(), "Max", "Muster", null, null, null));

        // Act
        var act = () => service.Login(new LoginRequestDto("max", "pw123"));

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("Anmeldung fehlgeschlagen!", ex.Message);
        Assert.Equal(0, await db.User.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_WhenLdapReturnsSuccessWithoutValidObjectGuid_ThrowsUnauthorizedAccessException(
        bool useEmptyGuid)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);
        Guid? objectGuid = useEmptyGuid ? Guid.Empty : null;

        _ldapServiceMock
            .Setup(l => l.Authenticate("max", "pw123"))
            .Returns(new LdapUserResultDto(true, objectGuid, "Max", "Muster", UserRole.Employee, null));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var act = () => service.Login(new LoginRequestDto("max", "pw123"));

        // Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal(0, await db.User.CountAsync());
    }

    [Fact]
    public async Task Login_NewEmployee_CreatesEmployeeAndRefreshTokenWithoutSystemMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);
        var ldapObjectGuid = Guid.NewGuid();

        _ldapServiceMock
            .Setup(l => l.Authenticate("lehrer1", "pw123"))
            .Returns(new LdapUserResultDto(true, ldapObjectGuid, "Eva", "Lehrer", UserRole.Employee, null));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("lehrer1", "pw123"));

        // Assert
        Assert.Empty(result.SystemMessages);
        Assert.Equal("access-token", result.LoginResponseDto.AccessToken);
        Assert.Equal("refresh-token", result.LoginResponseDto.RefreshToken);
        Assert.Equal(ldapObjectGuid, result.LoginResponseDto.UserId);
        Assert.Equal(UserRole.Employee, result.LoginResponseDto.Role);
        Assert.Null(result.LoginResponseDto.ClassName);

        var persistedUser = await db.User
            .AsNoTracking()
            .Include(u => u.Employee)
            .Include(u => u.RefreshTokens)
            .SingleAsync();

        Assert.Equal(ldapObjectGuid, persistedUser.UserId);
        Assert.Equal("lehrer1", persistedUser.Username);
        Assert.Equal("Eva", persistedUser.FirstName);
        Assert.Equal("Lehrer", persistedUser.LastName);
        Assert.NotNull(persistedUser.Employee);

        var token = Assert.Single(persistedUser.RefreshTokens);
        Assert.Equal("refresh-token", token.Token);
        Assert.Equal(0, await db.Chat.CountAsync());
    }

    [Fact]
    public async Task Login_AdministratorFirstAndSecondLogin_PersistsUserWithoutStudentOrEmployeeOrClassGroups()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);
        var adminGuid = Guid.NewGuid();

        _ldapServiceMock
            .SetupSequence(l => l.Authenticate("sysadmin", "pw123"))
            .Returns(new LdapUserResultDto(true, adminGuid, "System", "Admin", UserRole.Administrator, null))
            .Returns(new LdapUserResultDto(true, adminGuid, "System Neu", "Admin Neu", UserRole.Administrator, null));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.SetupSequence(t => t.GenerateRefreshToken())
            .Returns("refresh-token-1")
            .Returns("refresh-token-2");

        // Act
        var firstLogin = await service.Login(new LoginRequestDto("sysadmin", "pw123"));
        var secondLogin = await service.Login(new LoginRequestDto("sysadmin", "pw123"));

        // Assert
        Assert.Empty(firstLogin.SystemMessages);
        Assert.Equal(UserRole.Administrator, firstLogin.LoginResponseDto.Role);
        Assert.Null(firstLogin.LoginResponseDto.ClassName);
        Assert.Equal("refresh-token-1", firstLogin.LoginResponseDto.RefreshToken);

        Assert.Empty(secondLogin.SystemMessages);
        Assert.Equal(UserRole.Administrator, secondLogin.LoginResponseDto.Role);
        Assert.Null(secondLogin.LoginResponseDto.ClassName);
        Assert.Equal("refresh-token-2", secondLogin.LoginResponseDto.RefreshToken);

        var persistedAdmin = await db.User
            .AsNoTracking()
            .Include(u => u.Student)
            .Include(u => u.Employee)
            .Include(u => u.RefreshTokens)
            .SingleAsync();

        Assert.Equal(adminGuid, persistedAdmin.UserId);
        Assert.Equal("System Neu", persistedAdmin.FirstName);
        Assert.Equal("Admin Neu", persistedAdmin.LastName);
        Assert.Equal(UserRole.Administrator, persistedAdmin.Role);
        Assert.Null(persistedAdmin.Student);
        Assert.Null(persistedAdmin.Employee);
        Assert.Equal(2, persistedAdmin.RefreshTokens.Count);
        Assert.Equal(0, await db.Student.CountAsync());
        Assert.Equal(0, await db.Employee.CountAsync());
        Assert.Equal(0, await db.Chat.CountAsync());
        Assert.Equal(0, await db.UserChat.CountAsync());
    }

    [Fact]
    public async Task Login_NewStudentWithNewClass_CreatesUserStudentClassClassGroupAndReturnsSystemMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);
        var ldapObjectGuid = Guid.NewGuid();

        _ldapServiceMock
            .Setup(l => l.Authenticate("max", "pw123"))
            .Returns(new LdapUserResultDto(true, ldapObjectGuid, "Max", "Muster", UserRole.Student, "5AHIT"));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("max", "pw123"));

        // Assert
        var persistedUser = await db.User
            .AsNoTracking()
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync();

        Assert.Equal(ldapObjectGuid, persistedUser.UserId);
        Assert.Equal(ldapObjectGuid, result.LoginResponseDto.UserId);
        Assert.Equal("max", persistedUser.Username);
        Assert.Equal(UserRole.Student, persistedUser.Role);
        Assert.NotNull(persistedUser.Student?.Class);
        Assert.Equal("5AHIT", persistedUser.Student.Class.ClassName);
        Assert.Equal(1, await db.Class.CountAsync());
        Assert.Equal("5AHIT", result.LoginResponseDto.ClassName);

        var classChat = await db.Chat.AsNoTracking().SingleAsync();
        Assert.Equal(ChatType.ClassGroup, classChat.ChatType);
        Assert.Equal("5AHIT 2026/2027", classChat.Name);
        Assert.Equal("2026/2027", classChat.SchoolYear);
        Assert.True(await db.UserChat.AnyAsync(uc => uc.ChatId == classChat.ChatId && uc.UserId == persistedUser.UserId));

        Assert.Equal(2, result.SystemMessages.Count);
        Assert.Contains(result.SystemMessages, m => m.Content == "Klassengruppe 5AHIT 2026/2027 wurde automatisch erstellt.");
        Assert.Contains(result.SystemMessages, m => m.Content == "Max Muster wurde automatisch hinzugefügt.");
        Assert.Equal(2, await db.Message.CountAsync());
    }

    [Fact]
    public async Task Login_ExistingStudentChangesClass_UpdatesClassMovesClassGroupAndReturnsSystemMessages()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "4AHIT" };
        var oldClassChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2026/2027",
            Name = "4AHIT 2026/2027"
        };
        var userId = Guid.NewGuid();
        var existingUser = new User
        {
            UserId = userId,
            Username = "anna",
            FirstName = "Anna",
            LastName = "Alt",
            Role = UserRole.Student,
            LastLoginAt = DateTimeOffset.UtcNow.AddDays(-1),
            Student = new Student
            {
                UserId = userId,
                ClassId = oldClass.ClassId,
                Class = oldClass
            }
        };
        db.Class.Add(oldClass);
        db.Chat.Add(oldClassChat);
        db.User.Add(existingUser);
        db.UserChat.Add(new UserChat { UserId = userId, ChatId = oldClassChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _ldapServiceMock
            .Setup(l => l.Authenticate("anna", "pw123"))
            .Returns(new LdapUserResultDto(true, userId, "Anna", "Neu", UserRole.Student, "5AHIT"));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("anna", "pw123"));

        // Assert
        Assert.Equal(1, await db.User.CountAsync());
        Assert.Equal(1, await db.Student.CountAsync());
        Assert.Equal(2, await db.Class.CountAsync());

        var updatedUser = await db.User
            .AsNoTracking()
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .SingleAsync();

        Assert.Equal("Neu", updatedUser.LastName);
        Assert.Equal("5AHIT", updatedUser.Student?.Class?.ClassName);
        Assert.Equal("5AHIT", result.LoginResponseDto.ClassName);

        var newClassChat = await db.Chat.AsNoTracking().SingleAsync(c => c.Name == "5AHIT 2026/2027");
        Assert.False(await db.UserChat.AnyAsync(uc => uc.ChatId == oldClassChat.ChatId && uc.UserId == userId));
        Assert.True(await db.UserChat.AnyAsync(uc => uc.ChatId == newClassChat.ChatId && uc.UserId == userId));

        Assert.Equal(3, result.SystemMessages.Count);
        Assert.Contains(result.SystemMessages, m => m.ChatId == oldClassChat.ChatId && m.Content == "Anna Neu wurde automatisch entfernt.");
        Assert.Contains(result.SystemMessages, m => m.ChatId == newClassChat.ChatId && m.Content == "Klassengruppe 5AHIT 2026/2027 wurde automatisch erstellt.");
        Assert.Contains(result.SystemMessages, m => m.ChatId == newClassChat.ChatId && m.Content == "Anna Neu wurde automatisch hinzugefügt.");
    }

    [Fact]
    public async Task Login_ExistingStudentSameClass_DoesNotCreateSystemMessages()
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
        var userId = Guid.NewGuid();
        var existingUser = new User
        {
            UserId = userId,
            Username = "anna",
            FirstName = "Anna",
            LastName = "Muster",
            Role = UserRole.Student,
            Student = new Student
            {
                UserId = userId,
                ClassId = class5A.ClassId,
                Class = class5A
            }
        };
        db.Class.Add(class5A);
        db.Chat.Add(classChat);
        db.User.Add(existingUser);
        db.UserChat.Add(new UserChat { UserId = userId, ChatId = classChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _ldapServiceMock
            .Setup(l => l.Authenticate("anna", "pw123"))
            .Returns(new LdapUserResultDto(true, userId, "Anna", "Muster", UserRole.Student, "5AHIT"));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("anna", "pw123"));

        // Assert
        Assert.Empty(result.SystemMessages);
        Assert.Equal("5AHIT", result.LoginResponseDto.ClassName);
        Assert.Equal(1, await db.UserChat.CountAsync());
        Assert.Equal(0, await db.Message.CountAsync());
    }

    [Fact]
    public async Task Login_ExistingStudentChangesToEmployee_RemovesStudentAndClassGroupCreatesEmployeeAndClearsClassName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var oldClass = new Class { ClassId = Guid.NewGuid(), ClassName = "4AHIT" };
        var oldClassChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.ClassGroup,
            ClassId = oldClass.ClassId,
            SchoolYear = "2026/2027",
            Name = "4AHIT 2026/2027"
        };
        var userId = Guid.NewGuid();
        var existingUser = new User
        {
            UserId = userId,
            Username = "wechsel1",
            FirstName = "Tom",
            LastName = "Schueler",
            Role = UserRole.Student,
            Student = new Student
            {
                UserId = userId,
                ClassId = oldClass.ClassId,
                Class = oldClass
            }
        };
        db.Class.Add(oldClass);
        db.Chat.Add(oldClassChat);
        db.User.Add(existingUser);
        db.UserChat.Add(new UserChat { UserId = userId, ChatId = oldClassChat.ChatId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        User? tokenUser = null;
        string? classNameDuringTokenGeneration = null;
        _ldapServiceMock
            .Setup(l => l.Authenticate("wechsel1", "pw123"))
            .Returns(new LdapUserResultDto(true, userId, "Tom", "Lehrer", UserRole.Employee, null));
        _tokenServiceMock
            .Setup(t => t.GenerateAccessToken(It.IsAny<User>()))
            .Callback<User>(u =>
            {
                tokenUser = u;
                classNameDuringTokenGeneration = u.Student?.Class?.ClassName;
            })
            .Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("wechsel1", "pw123"));

        // Assert
        Assert.Equal(UserRole.Employee, result.LoginResponseDto.Role);
        Assert.Null(result.LoginResponseDto.ClassName);
        Assert.NotNull(tokenUser);
        Assert.Null(classNameDuringTokenGeneration);

        Assert.Equal(0, await db.Student.CountAsync());
        Assert.Equal(1, await db.Employee.CountAsync());
        Assert.False(await db.UserChat.AnyAsync(uc => uc.ChatId == oldClassChat.ChatId && uc.UserId == userId));

        var removalMsg = Assert.Single(result.SystemMessages);
        Assert.Equal(oldClassChat.ChatId, removalMsg.ChatId);
        Assert.Equal("Tom Lehrer wurde automatisch entfernt.", removalMsg.Content);
    }

    [Fact]
    public async Task Login_ExistingEmployeeChangesToStudent_RemovesEmployeeCreatesStudentWithClassAndAddsToClassGroup()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var userId = Guid.NewGuid();
        var existingUser = new User
        {
            UserId = userId,
            Username = "wechsel2",
            FirstName = "Lisa",
            LastName = "Lehrer",
            Role = UserRole.Employee,
            Employee = new Employee { UserId = userId }
        };
        db.User.Add(existingUser);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _ldapServiceMock
            .Setup(l => l.Authenticate("wechsel2", "pw123"))
            .Returns(new LdapUserResultDto(true, userId, "Lisa", "Schuelerin", UserRole.Student, "3AHIT"));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("wechsel2", "pw123"));

        // Assert
        Assert.Equal(UserRole.Student, result.LoginResponseDto.Role);
        Assert.Equal("3AHIT", result.LoginResponseDto.ClassName);
        Assert.Equal(0, await db.Employee.CountAsync());
        Assert.Equal(1, await db.Student.CountAsync());
        Assert.Equal(2, result.SystemMessages.Count);
        Assert.True(await db.Chat.AnyAsync(c => c.ChatType == ChatType.ClassGroup && c.Name == "3AHIT 2026/2027"));
        Assert.True(await db.UserChat.AnyAsync(uc => uc.UserId == userId));
    }

    [Fact]
    public async Task Login_WhenMessageServiceThrowsDuringTransaction_RollsBackAllChanges()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var failingMessageService = new Mock<IMessageService>();
        failingMessageService
            .Setup(m => m.CreateSystemMessage(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Systemnachricht fehlgeschlagen"));

        var service = CreateService(db, messageService: failingMessageService.Object);

        _ldapServiceMock
            .Setup(l => l.Authenticate("rollbackuser", "pw123"))
            .Returns(new LdapUserResultDto(true, Guid.NewGuid(), "Max", "Rollback", UserRole.Student, "5AHIT"));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var act = () => service.Login(new LoginRequestDto("rollbackuser", "pw123"));

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(act);
        db.ChangeTracker.Clear();

        Assert.Equal(0, await db.User.CountAsync());
        Assert.Equal(0, await db.Student.CountAsync());
        Assert.Equal(0, await db.Class.CountAsync());
        Assert.Equal(0, await db.Chat.CountAsync());
        Assert.Equal(0, await db.UserChat.CountAsync());
        Assert.Equal(0, await db.RefreshToken.CountAsync());
    }

    [Fact]
    public async Task Login_ExistingUserWithChangedUsername_FindsUserByObjectGuidAndUpdatesUsername()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var objectGuid = Guid.NewGuid();
        var existingUser = new User
        {
            UserId = objectGuid,
            Username = "anna.alt",
            FirstName = "Anna",
            LastName = "Alt",
            Role = UserRole.Employee,
            Employee = new Employee { UserId = objectGuid }
        };
        db.User.Add(existingUser);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _ldapServiceMock
            .Setup(l => l.Authenticate("anna.neu", "pw123"))
            .Returns(new LdapUserResultDto(true, objectGuid, "Anna", "Neu", UserRole.Employee, null));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("refresh-token");

        // Act
        var result = await service.Login(new LoginRequestDto("anna.neu", "pw123"));

        // Assert
        Assert.Equal(objectGuid, result.LoginResponseDto.UserId);
        var persistedUser = await db.User.AsNoTracking().SingleAsync();
        Assert.Equal(objectGuid, persistedUser.UserId);
        Assert.Equal("anna.neu", persistedUser.Username);
        Assert.Equal("Neu", persistedUser.LastName);
    }

    [Fact]
    public async Task RefreshTokens_ValidToken_RotatesRefreshTokenAndReturnsNewTokens()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Username = "s1",
            FirstName = "Anna",
            LastName = "Test",
            Role = UserRole.Employee
        };
        db.RefreshToken.Add(new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            Token = "old-token",
            UserId = user.UserId,
            User = user,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(3)
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("new-access");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("new-refresh");

        // Act
        var result = await service.RefreshTokens("old-token");

        // Assert
        Assert.Equal(new TokenResultDto("new-access", "new-refresh"), result);
        Assert.False(await db.RefreshToken.AnyAsync(r => r.Token == "old-token"));
        var stored = await db.RefreshToken.AsNoTracking().SingleAsync();
        Assert.Equal("new-refresh", stored.Token);
    }

    [Fact]
    public async Task RefreshTokens_StudentWithClass_LoadsClassForTokenGeneration()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var studentClass = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            Username = "s_class",
            FirstName = "Anna",
            LastName = "Schueler",
            Role = UserRole.Student,
            Student = new Student
            {
                UserId = userId,
                ClassId = studentClass.ClassId,
                Class = studentClass
            }
        };
        db.RefreshToken.Add(new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            Token = "student-token",
            UserId = userId,
            User = user,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(3)
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        string? capturedClassName = null;
        _tokenServiceMock
            .Setup(t => t.GenerateAccessToken(It.IsAny<User>()))
            .Callback<User>(u => capturedClassName = u.Student?.Class?.ClassName)
            .Returns("new-access");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("new-refresh");

        // Act
        var result = await service.RefreshTokens("student-token");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("5AHIT", capturedClassName);
    }

    [Fact]
    public async Task RefreshTokens_InvalidOrExpiredToken_ReturnsNull()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Username = "s2",
            FirstName = "Paul",
            LastName = "Test",
            Role = UserRole.Employee
        };
        db.RefreshToken.Add(new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            Token = "expired-token",
            UserId = user.UserId,
            User = user,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5)
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);

        // Act
        var unknownResult = await service.RefreshTokens("unknown-token");
        var expiredResult = await service.RefreshTokens("expired-token");

        // Assert
        Assert.Null(unknownResult);
        Assert.Null(expiredResult);
        Assert.Equal(1, await db.RefreshToken.CountAsync());
        _tokenServiceMock.Verify(t => t.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task Login_ExistingUserWithNullLdapNames_PreservesExistingFirstAndLastName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var userId = Guid.NewGuid();
        var existingUser = new User
        {
            UserId = userId,
            Username = "keepname",
            FirstName = "Anna",
            LastName = "Muster",
            Role = UserRole.Employee,
            Employee = new Employee { UserId = userId }
        };
        db.User.Add(existingUser);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _ldapServiceMock
            .Setup(l => l.Authenticate("keepname", "pw123"))
            .Returns(new LdapUserResultDto(true, userId, null, null, UserRole.Employee, null));
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("new-refresh");

        // Act
        var result = await service.Login(new LoginRequestDto("keepname", "pw123"));

        // Assert
        Assert.Equal("Anna", result.LoginResponseDto.FirstName);
        Assert.Equal("Muster", result.LoginResponseDto.LastName);
    }

    [Fact]
    public async Task RefreshTokens_Administrator_RotatesTokenAndReturnsTokens()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Username = "sysadmin",
            FirstName = "System",
            LastName = "Admin",
            Role = UserRole.Administrator
        };
        db.RefreshToken.Add(new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            Token = "admin-old-token",
            UserId = user.UserId,
            User = user,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(5)
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("admin-access");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("admin-new-token");

        // Act
        var result = await service.RefreshTokens("admin-old-token");

        // Assert
        Assert.Equal(new TokenResultDto("admin-access", "admin-new-token"), result);
        Assert.True(await db.RefreshToken.AnyAsync(r => r.Token == "admin-new-token"));
        Assert.False(await db.RefreshToken.AnyAsync(r => r.Token == "admin-old-token"));
    }

    [Fact]
    public async Task RevokeToken_ExistingToken_RemovesTokenAndReturnsTrue()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Username = "s3",
            FirstName = "Sara",
            LastName = "Test",
            Role = UserRole.Employee
        };
        db.RefreshToken.Add(new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            Token = "active-token",
            UserId = user.UserId,
            User = user,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = CreateService(db);

        // Act
        var result = await service.RevokeToken("active-token");

        // Assert
        Assert.True(result);
        Assert.Equal(0, await db.RefreshToken.CountAsync());
    }

    [Fact]
    public async Task RevokeToken_UnknownToken_ReturnsFalse()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = CreateService(db);

        // Act
        var result = await service.RevokeToken("unknown-token");

        // Assert
        Assert.False(result);
    }
}