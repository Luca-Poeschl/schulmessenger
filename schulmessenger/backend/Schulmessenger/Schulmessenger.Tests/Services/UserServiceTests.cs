using Schulmessenger.Application.Models;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für die Benutzerabfrage und Chat-Mitglieder-Filterung im UserService.
/// </summary>
public class UserServiceTests
{
    private static int _userCounter;

    private static Class CreateClass(string className) => new()
    {
        ClassId = Guid.NewGuid(),
        ClassName = className
    };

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
    public async Task GetUsers_ReturnsAllUsersWithClassName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class5A = CreateClass("5AHIF");
        var studentWithClass = CreateStudent("Anna", "Bauer", class5A);
        var studentWithoutClass = CreateStudent("Lukas", "Huber");
        var employee = CreateEmployee("Sabine", "Lehrer");

        db.Class.Add(class5A);
        db.User.AddRange(studentWithClass, studentWithoutClass, employee);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUsers();

        // Assert
        Assert.Equal(3, result.Count);
        Assert.Contains(new UserDto(studentWithClass.UserId, "Anna", "Bauer", UserRole.Student, "5AHIF"), result);
        Assert.Contains(
            new UserDto(studentWithoutClass.UserId, "Lukas", "Huber", UserRole.Student, null),
            result);
        Assert.Contains(new UserDto(employee.UserId, "Sabine", "Lehrer", UserRole.Employee, null), result);
    }

    [Fact]
    public async Task GetUsers_ExcludesAdministrators()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateStudent("Anna", "Bauer");
        var admin = CreateAdministrator("System", "Admin");

        db.User.AddRange(student, admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUsers();

        // Assert
        var single = Assert.Single(result);
        Assert.Equal(student.UserId, single.UserId);
        Assert.DoesNotContain(result, u => u.UserId == admin.UserId || u.Role == UserRole.Administrator);
    }

    [Fact]
    public async Task GetUsers_OrdersStudentsBeforeEmployeesAndBfsClassesFirstDescending()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class1A = CreateClass("1AHIF");
        var classBfs24 = CreateClass("BFS24");
        var classBfs25 = CreateClass("BFS25");
        var classFs25 = CreateClass("FS25");

        var empBeta = CreateEmployee("Anna", "Beta");
        var empAlpha = CreateEmployee("Zoe", "Alpha");
        var noClassZiegler = CreateStudent("Mia", "Ziegler");
        var noClassAaron = CreateStudent("Lukas", "Aaron");
        var student1A = CreateStudent("Tim", "Bauer", class1A);
        var studentFs25 = CreateStudent("Clara", "Meier", classFs25);
        var studentBfs24 = CreateStudent("Max", "Huber", classBfs24);
        var studentBfs25 = CreateStudent("Lena", "Graf", classBfs25);

        db.Class.AddRange(class1A, classBfs24, classBfs25, classFs25);
        db.User.AddRange(empBeta, noClassZiegler, student1A, studentBfs24, empAlpha, studentFs25, noClassAaron, studentBfs25);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUsers();

        // Assert
        Guid[] expectedOrder =
        [
            studentBfs25.UserId,
            studentBfs24.UserId,
            studentFs25.UserId,
            student1A.UserId,
            noClassAaron.UserId,
            noClassZiegler.UserId,
            empAlpha.UserId,
            empBeta.UserId
        ];
        Assert.Equal(expectedOrder, result.Select(u => u.UserId).ToArray());
    }

    [Fact]
    public async Task GetFilteredUsers_EmployeeSender_OrdersEmployeesFirstThenStudentsByBfsAndClassDescending()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class1A = CreateClass("1AHIF");
        var class2B = CreateClass("2BHIF");
        var classBfs25 = CreateClass("BFS25");

        var sender = CreateEmployee("Sender", "Person");
        var empBeta = CreateEmployee("Anna", "Beta");
        var empAlpha = CreateEmployee("Zoe", "Alpha");
        var noClassZiegler = CreateStudent("Mia", "Ziegler");
        var noClassAaron = CreateStudent("Lukas", "Aaron");
        var class2BMeier = CreateStudent("Clara", "Meier", class2B);
        var class1ABauerMax = CreateStudent("Max", "Bauer", class1A);
        var class1ABauerAnna = CreateStudent("Anna", "Bauer", class1A);
        var classBfs25Student = CreateStudent("Ben", "Winter", classBfs25);

        db.Class.AddRange(class2B, class1A, classBfs25);
        db.User.AddRange(
            sender,
            empBeta,
            noClassZiegler,
            class2BMeier,
            empAlpha,
            class1ABauerMax,
            noClassAaron,
            class1ABauerAnna,
            classBfs25Student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetFilteredUsers(sender.UserId, null);

        // Assert
        Assert.DoesNotContain(result, u => u.UserId == sender.UserId);
        Guid[] expectedOrder =
        [
            empAlpha.UserId,
            empBeta.UserId,
            classBfs25Student.UserId,
            class2BMeier.UserId,
            class1ABauerAnna.UserId,
            class1ABauerMax.UserId,
            noClassAaron.UserId,
            noClassZiegler.UserId
        ];
        Assert.Equal(expectedOrder, result.Select(u => u.UserId).ToArray());
    }

    [Fact]
    public async Task GetFilteredUsers_StudentSender_OrdersStudentsFirstByBfsAndClassDescendingThenEmployees()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class1A = CreateClass("1AHIF");
        var classBfs25 = CreateClass("BFS25");

        var sender = CreateStudent("Sender", "Schueler", class1A);
        var empAlpha = CreateEmployee("Zoe", "Alpha");
        var noClassAaron = CreateStudent("Lukas", "Aaron");
        var class1ABauer = CreateStudent("Anna", "Bauer", class1A);
        var classBfs25Student = CreateStudent("Ben", "Winter", classBfs25);

        db.Class.AddRange(class1A, classBfs25);
        db.User.AddRange(sender, empAlpha, noClassAaron, class1ABauer, classBfs25Student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetFilteredUsers(sender.UserId, null);

        // Assert
        Assert.DoesNotContain(result, u => u.UserId == sender.UserId);
        Guid[] expectedOrder =
        [
            classBfs25Student.UserId,
            class1ABauer.UserId,
            noClassAaron.UserId,
            empAlpha.UserId
        ];
        Assert.Equal(expectedOrder, result.Select(u => u.UserId).ToArray());
    }

    [Fact]
    public async Task GetFilteredUsers_WithExcludedChat_ExcludesSenderAndChatMembers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateEmployee("Sender", "Admin");
        var excludedMember = CreateStudent("Max", "Excluded");
        var otherChatMember = CreateStudent("Mia", "Other");
        var freeUser = CreateEmployee("Eva", "Frei");

        var excludedChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Groupchat,
            Name = "Gruppe 1"
        };
        var otherChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = ChatType.Groupchat,
            Name = "Gruppe 2"
        };

        db.User.AddRange(sender, excludedMember, otherChatMember, freeUser);
        db.Chat.AddRange(excludedChat, otherChat);
        db.UserChat.AddRange(
            new UserChat { ChatId = excludedChat.ChatId, UserId = sender.UserId },
            new UserChat { ChatId = excludedChat.ChatId, UserId = excludedMember.UserId },
            new UserChat { ChatId = otherChat.ChatId, UserId = sender.UserId },
            new UserChat { ChatId = otherChat.ChatId, UserId = otherChatMember.UserId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetFilteredUsers(sender.UserId, excludedChat.ChatId);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, u => u.UserId == sender.UserId);
        Assert.DoesNotContain(result, u => u.UserId == excludedMember.UserId);
        Assert.Contains(result, u => u.UserId == otherChatMember.UserId);
        Assert.Contains(result, u => u.UserId == freeUser.UserId);
    }

    [Fact]
    public async Task GetFilteredUsers_ExcludesAdministrators()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var sender = CreateEmployee("Sender", "Person");
        var freeUser = CreateStudent("Anna", "Bauer");
        var admin = CreateAdministrator("System", "Admin");

        db.User.AddRange(sender, freeUser, admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetFilteredUsers(sender.UserId, null);

        // Assert
        var single = Assert.Single(result);
        Assert.Equal(freeUser.UserId, single.UserId);
        Assert.DoesNotContain(result, u => u.UserId == admin.UserId || u.Role == UserRole.Administrator);
    }

    [Fact]
    public async Task GetUser_ExistingStudentWithClass_ReturnsUserDtoWithClassName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class3A = CreateClass("3AHIF");
        var student = CreateStudent("Laura", "Weber", class3A);

        db.Class.Add(class3A);
        db.User.Add(student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUser(student.UserId);

        // Assert
        Assert.Equal(new UserDto(student.UserId, "Laura", "Weber", UserRole.Student, "3AHIF"), result);
    }

    [Fact]
    public async Task GetUser_ExistingEmployee_ReturnsUserDtoWithNullClassName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var employee = CreateEmployee("Martin", "Koch");

        db.User.Add(employee);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUser(employee.UserId);

        // Assert
        Assert.Equal(new UserDto(employee.UserId, "Martin", "Koch", UserRole.Employee, null), result);
    }

    [Fact]
    public async Task GetUser_WhenUserIsAdministrator_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var admin = CreateAdministrator("System", "Admin");
        db.User.Add(admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var act = () => service.GetUser(admin.UserId);

        // Assert
        var ex = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("User nicht gefunden!", ex.Message);
    }

    [Fact]
    public async Task GetUser_UnknownUser_ThrowsArgumentException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = new UserService(db);

        // Act
        var act = () => service.GetUser(Guid.NewGuid());

        // Assert
        var ex = await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.Equal("User nicht gefunden!", ex.Message);
    }

    [Fact]
    public async Task GetUsers_ByUserIds_ReturnsMatchingUsers()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class4B = CreateClass("4BHIF");
        var studentWithClass = CreateStudent("Elena", "Graf", class4B);
        var employee = CreateEmployee("Markus", "Weiss");
        var ignoredUser = CreateStudent("Tom", "Ignoriert");

        db.Class.Add(class4B);
        db.User.AddRange(studentWithClass, employee, ignoredUser);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUsers([studentWithClass.UserId, employee.UserId, Guid.NewGuid()]);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains(new UserDto(studentWithClass.UserId, "Elena", "Graf", UserRole.Student, "4BHIF"), result);
        Assert.Contains(new UserDto(employee.UserId, "Markus", "Weiss", UserRole.Employee, null), result);
        Assert.DoesNotContain(result, u => u.UserId == ignoredUser.UserId);
    }

    [Fact]
    public async Task GetUsers_ByUserIds_ExcludesAdministrators()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateStudent("Elena", "Graf");
        var admin = CreateAdministrator("System", "Admin");

        db.User.AddRange(student, admin);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUsers([student.UserId, admin.UserId]);

        // Assert
        var single = Assert.Single(result);
        Assert.Equal(student.UserId, single.UserId);
        Assert.DoesNotContain(result, u => u.UserId == admin.UserId || u.Role == UserRole.Administrator);
    }

    [Fact]
    public async Task GetUsers_ByUserIds_EmptyList_ReturnsEmpty()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        db.User.Add(CreateEmployee("Markus", "Weiss"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUsers([]);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetUser_StudentWithoutClass_ReturnsUserDtoWithNullClassName()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var student = CreateStudent("Mia", "OhneKlasse", null);
        db.User.Add(student);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new UserService(db);

        // Act
        var result = await service.GetUser(student.UserId);

        // Assert
        Assert.Equal(new UserDto(student.UserId, "Mia", "OhneKlasse", UserRole.Student, null), result);
    }
}