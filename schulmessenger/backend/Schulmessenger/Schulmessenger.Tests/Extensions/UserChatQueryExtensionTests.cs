using Schulmessenger.Application.Extension;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Extensions;

/// <summary>
/// Unit-Tests für die Berechtigungs-, Admin- und Archivierungsprüfungen in UserChatQueryExtension.
/// </summary>
public class UserChatQueryExtensionTests
{
    private static int _userCounter;

    private static User CreateUser() => new()
    {
        UserId = Guid.NewGuid(),
        Username = $"ext{Interlocked.Increment(ref _userCounter)}",
        FirstName = "Max",
        LastName = "Muster",
        Role = UserRole.Student
    };

    private static Chat CreateChat(ChatType chatType, bool isSystemArchived = false) => new()
    {
        ChatId = Guid.NewGuid(),
        ChatType = chatType,
        Name = chatType == ChatType.Direct ? null : "Testchat",
        IsSystemArchived = isSystemArchived
    };

    [Fact]
    public async Task GetAuthorizedUserChat_NotMemberOrUnknownChat_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var member = CreateUser();
        var outsider = CreateUser();
        var chat = CreateChat(ChatType.Groupchat);

        db.User.AddRange(member, outsider);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = member.UserId, ChatId = chat.ChatId, IsAdmin = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var actOutsider = () => db.UserChat.GetAuthorizedUserChat(chat.ChatId, outsider.UserId);
        var actUnknownChat = () => db.UserChat.GetAuthorizedUserChat(Guid.NewGuid(), member.UserId);

        // Assert
        var exOutsider = await Assert.ThrowsAsync<UnauthorizedAccessException>(actOutsider);
        var exUnknown = await Assert.ThrowsAsync<UnauthorizedAccessException>(actUnknownChat);
        Assert.Equal("Benutzer nicht gefunden oder nicht Mitglied des Chats!", exOutsider.Message);
        Assert.Equal("Benutzer nicht gefunden oder nicht Mitglied des Chats!", exUnknown.Message);
    }

    [Theory]
    [InlineData(ChatType.Direct)]
    [InlineData(ChatType.ClassGroup)]
    public async Task GetAuthorizedUserChat_RequireGroupChatOnly_NonGroupChat_ThrowsInvalidOperationException(
        ChatType chatType)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat(chatType);

        db.User.Add(user);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var act = () => db.UserChat.GetAuthorizedUserChat(chat.ChatId, user.UserId, requireGroupChatOnly: true);

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("Diese Aktion ist nur in normalen Gruppenchats möglich!", ex.Message);
    }

    [Fact]
    public async Task GetAuthorizedUserChat_RequireAdmin_NonAdmin_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat(ChatType.Groupchat);

        db.User.Add(user);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = false });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var act = () => db.UserChat.GetAuthorizedUserChat(chat.ChatId, user.UserId, requireAdmin: true);

        // Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
        Assert.Equal("Für diese Aktion werden Admin-Rechte benötigt!", ex.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAuthorizedUserChat_SystemArchivedChat_ThrowsInvalidOperationException(
        bool allowPersonallyArchived)
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat(ChatType.ClassGroup, isSystemArchived: true);

        db.User.Add(user);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var act = () => db.UserChat.GetAuthorizedUserChat(
            chat.ChatId,
            user.UserId,
            allowPersonallyArchived: allowPersonallyArchived);

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("Dieser Chat wurde vom System archiviert und ist schreibgeschützt!", ex.Message);
    }

    [Fact]
    public async Task GetAuthorizedUserChat_PersonallyArchivedChat_WhenNotAllowed_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat(ChatType.Groupchat);

        db.User.Add(user);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = true, IsArchived = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var act = () => db.UserChat.GetAuthorizedUserChat(
            chat.ChatId,
            user.UserId,
            allowPersonallyArchived: false);

        // Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Equal("Entarchiviere den Chat zuerst, um diese Aktion auszuführen!", ex.Message);
    }

    [Fact]
    public async Task GetAuthorizedUserChat_PersonallyArchivedChat_WhenAllowed_ReturnsUserChatWithChatLoaded()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat(ChatType.Groupchat);

        db.User.Add(user);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = false, IsArchived = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var result = await db.UserChat.GetAuthorizedUserChat(
            chat.ChatId,
            user.UserId,
            requireGroupChatOnly: true,
            requireAdmin: false,
            allowPersonallyArchived: true);

        // Assert
        Assert.Equal(user.UserId, result.UserId);
        Assert.Equal(chat.ChatId, result.ChatId);
        Assert.True(result.IsArchived);
        Assert.NotNull(result.Chat);
        Assert.Equal("Testchat", result.Chat.Name);
    }

    [Fact]
    public async Task GetAuthorizedUserChat_ValidGroupchatAdmin_ReturnsUserChatWithChatLoaded()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var user = CreateUser();
        var chat = CreateChat(ChatType.Groupchat);

        db.User.Add(user);
        db.Chat.Add(chat);
        db.UserChat.Add(new UserChat { UserId = user.UserId, ChatId = chat.ChatId, IsAdmin = true, IsArchived = false });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Act
        var result = await db.UserChat.GetAuthorizedUserChat(
            chat.ChatId,
            user.UserId,
            requireGroupChatOnly: true,
            requireAdmin: true,
            allowPersonallyArchived: false);

        // Assert
        Assert.Equal(user.UserId, result.UserId);
        Assert.Equal(chat.ChatId, result.ChatId);
        Assert.True(result.IsAdmin);
        Assert.NotNull(result.Chat);
        Assert.Equal(ChatType.Groupchat, result.Chat.ChatType);
    }
}