using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Extension;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Verwaltet Chats, Gruppenmitgliedschaften, Dateianhänge und Archivierungen.
/// </summary>
public class ChatService(ISchulmessengerDbContext db, IMessageService messageService, IUserService userService)
    : IChatService
{
    /// <summary>
    /// Lädt die Details eines einzelnen Chats für ein Mitglied.
    /// </summary>
    /// <param name="chatId">Eindeutige ID des gesuchten Chats.</param>
    /// <param name="senderId">ID des abrufenden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Die Chat-Daten für die Anzeige im Frontend.</returns>
    /// <exception cref="ArgumentException">Chat wurde für diesen Benutzer nicht gefunden.</exception>
    public async Task<ChatDto> GetChat(Guid chatId, Guid senderId, CancellationToken cancellationToken = default)
    {
        var chat = await db.UserChat
            .AsNoTracking()
            .Where(uc => uc.ChatId == chatId && uc.UserId == senderId)
            .OrderByDescending(uc => uc.Chat.LastMessage != null ? uc.Chat.LastMessage.SentAt : uc.Chat.CreatedAt)
            .Select(uc => new ChatDto(uc.ChatId,
                uc.Chat.ChatType != ChatType.Direct
                    ? uc.Chat.Name! // Groupchats haben immer einen Namen!
                    : uc.Chat.UserChats
                          .Where(otherUc => otherUc.UserId != senderId)
                          .Select(otherUc => $"{otherUc.User.FirstName} {otherUc.User.LastName}").FirstOrDefault() ??
                      "Gelöschter Benutzer",
                uc.Chat.Description,
                uc.Chat.ChatType,
                uc.Chat.LastMessageId,
                uc.Chat.LastMessage != null
                    ? uc.Chat.LastMessage.Content == "" && uc.Chat.LastMessage.MessageAttachments.Count > 0
                        ? $"{uc.Chat.LastMessage.MessageAttachments.Count} {(uc.Chat.LastMessage.MessageAttachments.Count == 1 ? "Anhang" : "Anhänge")}"
                        : uc.Chat.LastMessage.Content
                    : null,
                uc.Chat.LastMessage != null
                    ? uc.Chat.LastMessage.IsSystemMessage
                        ? "System"
                        : uc.Chat.LastMessage.Sender != null
                            ? $"{uc.Chat.LastMessage.Sender.FirstName} {uc.Chat.LastMessage.Sender.LastName}"
                            : "Gelöschter Benutzer"
                    : null,
                uc.Chat.LastMessage != null ? uc.Chat.LastMessage.SentAt : null,
                uc.Chat.CreatedAt,
                uc.Chat.IsSystemArchived,
                uc.IsArchived,
                uc.Chat.ChatType != ChatType.Direct
                    ? null
                    : uc.Chat.UserChats
                        .Where(otherUc => otherUc.UserId != senderId)
                        .Select(otherUc => (Guid?)otherUc.UserId).FirstOrDefault()))
            .FirstOrDefaultAsync(cancellationToken);
        return chat ?? throw new ArgumentException("Chat nicht gefunden!");
    }

    /// <summary>
    /// Lädt alle Chats eines Benutzers sortiert nach der letzten Aktivität.
    /// </summary>
    /// <param name="userId">ID des angemeldeten Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Sortierte Liste aller Chats des Benutzers.</returns>
    public async Task<IReadOnlyList<ChatDto>> GetChats(Guid userId, CancellationToken cancellationToken = default)
    {
        var chatDtos = await db.UserChat
            .AsNoTracking()
            .Where(uc => uc.UserId == userId)
            .OrderByDescending(uc => uc.Chat.LastMessage != null ? uc.Chat.LastMessage.SentAt : uc.Chat.CreatedAt)
            .Select(uc => new ChatDto(uc.ChatId,
                uc.Chat.ChatType != ChatType.Direct
                    ? uc.Chat.Name! // Groupchats haben immer einen Namen!
                    : uc.Chat.UserChats
                          .Where(otherUc => otherUc.UserId != userId)
                          .Select(otherUc => $"{otherUc.User.FirstName} {otherUc.User.LastName}").FirstOrDefault() ??
                      "Gelöschter Benutzer",
                uc.Chat.Description,
                uc.Chat.ChatType,
                uc.Chat.LastMessageId,
                uc.Chat.LastMessage != null
                    ? uc.Chat.LastMessage.Content == "" && uc.Chat.LastMessage.MessageAttachments.Count > 0
                        ? $"{uc.Chat.LastMessage.MessageAttachments.Count} {(uc.Chat.LastMessage.MessageAttachments.Count == 1 ? "Anhang" : "Anhänge")}"
                        : uc.Chat.LastMessage.Content
                    : null,
                uc.Chat.LastMessage != null
                    ? uc.Chat.LastMessage.IsSystemMessage
                        ? "System"
                        : uc.Chat.LastMessage.Sender != null
                            ? $"{uc.Chat.LastMessage.Sender.FirstName} {uc.Chat.LastMessage.Sender.LastName}"
                            : "Gelöschter Benutzer"
                    : null,
                uc.Chat.LastMessage != null ? uc.Chat.LastMessage.SentAt : null,
                uc.Chat.CreatedAt,
                uc.Chat.IsSystemArchived,
                uc.IsArchived,
                uc.Chat.ChatType != ChatType.Direct
                    ? null
                    : uc.Chat.UserChats
                        .Where(otherUc => otherUc.UserId != userId)
                        .Select(otherUc => (Guid?)otherUc.UserId).FirstOrDefault()))
            .ToListAsync(cancellationToken);

        return chatDtos;
    }

    /// <summary>
    /// Gibt alle Mitglieder eines Chats inklusive Rolle und Klasseninfo sortiert zurück.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="senderId">ID des abrufenden Chat-Mitglieds.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Sortierte Liste der Chat-Mitglieder.</returns>
    /// <exception cref="ArgumentException">Benutzer oder Chat nicht gefunden bzw. Benutzer ist kein Mitglied.</exception>
    public async Task<IReadOnlyCollection<UserOnChatInfoDto>> GetChatUsers(Guid chatId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        var chatUsersDtos = await db.UserChat
            .AsNoTracking()
            .Where(uc => uc.ChatId == chatId && uc.Chat.UserChats.Any(uci => uci.UserId == senderId))
            .OrderByDescending(uc => uc.UserId == senderId)
            .ThenByDescending(uc => uc.IsAdmin)
            .ThenBy(uc => uc.User.Student == null)
            .ThenBy(uc => uc.User.Student!.Class == null)
            .ThenBy(uc => uc.User.Student!.Class!.ClassName)
            .ThenBy(uc => uc.User.LastName)
            .ThenBy(uc => uc.User.FirstName)
            .Select(uc =>
                new UserOnChatInfoDto(uc.UserId, uc.User.FirstName, uc.User.LastName, uc.User.Role, uc.IsAdmin,
                    uc.User.Student != null && uc.User.Student.Class != null ? uc.User.Student.Class.ClassName : ""))
            .ToListAsync(cancellationToken);

        if (chatUsersDtos.Count == 0)
            throw new ArgumentException("Benutzer/Chat nicht gefunden oder nicht Mitglied des Chats!");

        return chatUsersDtos;
    }

    /// <summary>
    /// Erstellt einen neuen Direkt- oder Gruppenchat inklusive Start-Systemnachricht.
    /// </summary>
    /// <param name="chatCreateDto">Daten für den neuen Chat (Typ, Name, Beschreibung und Mitglieder).</param>
    /// <param name="creatorId">ID des Benutzers, der den Chat anlegt.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Speichervorgangs.</param>
    /// <returns>Der neu erstellte Chat inklusive initialer Systemnachricht.</returns>
    /// <exception cref="ArgumentException">Ungültiger Creator, ungültige Teilnehmerauswahl, doppelter Direktchat, fehlender Gruppenname, Rollenkonflikt oder ungültiger Chat-Typ.</exception>
    /// <exception cref="Exception">Unerwarteter Datenbankfehler beim Speichern des Chats oder der Systemnachricht.</exception>
    public async Task<ChatDto?>
        CreateChat(ChatCreateDto chatCreateDto, Guid creatorId, CancellationToken cancellationToken = default)
    {
        var creator = await db.User
            .Where(c => c.UserId == creatorId)
            .FirstOrDefaultAsync(cancellationToken);

        if (creator == null)
            throw new ArgumentException("Ungültiger User als Creator übergeben");

        var chatUsers = chatCreateDto.Users.Distinct().ToList();

        // Überlegung ob Gruppen theoretisch auch nur den Creator haben dürfen
        if (chatUsers.Count < 1)
            throw new ArgumentException("Bei der Chat-Erstellung muss mindestens ein anderer User angegeben werden!");

        if (chatUsers.Count > 49)
            throw new ArgumentException("Bei der Chat-Erstellung dürfen maximal 49 andere User angegeben werden!");

        var newChat = new Chat
        {
            ChatId = Guid.NewGuid(),
            ChatType = chatCreateDto.ChatType,
            Name = chatCreateDto.Name,
            Description = chatCreateDto.Description
        };

        newChat.UserChats.Add(new UserChat
        {
            User = creator,
            IsAdmin = true
        });

        User? otherUser = null;
        if (chatCreateDto.ChatType == ChatType.Direct)
        {
            if (chatUsers.Count != 1)
            {
                throw new ArgumentException(
                    "Es darf bei einem Direktchat nur genau ein anderer User angegeben werden!");
            }

            var otherUserId = chatUsers.FirstOrDefault(u => u.UserId != creatorId)?.UserId;

            if (otherUserId == null)
                throw new ArgumentException("Man kann keinen Direktchat mit sich selbst erstellen!");

            otherUser = await db.User
                .Where(c => c.UserId == otherUserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (otherUser == null)
                throw new ArgumentException("Angegebener User wurde nicht gefunden!");

            if (otherUser.UserId == creatorId)
                throw new ArgumentException("Man kann keinen Direktchat mit sich selbst erstellen!");

            if (await db.Chat.AnyAsync(c =>
                    c.ChatType == ChatType.Direct && c.UserChats.Any(uc => uc.UserId == otherUser.UserId)
                                                  && c.UserChats.Any(uc => uc.UserId == creatorId), cancellationToken))
            {
                throw new ArgumentException("Es gibt schon einen Direktchat zwischen beiden Benutzern!");
            }

            newChat.UserChats.Add(new UserChat
            {
                User = otherUser,
                IsAdmin = true
            }); // Im Direktchat sind beide gleichberechtigt

            newChat.Name = null;
            newChat.Description = null;
        }
        else if (chatCreateDto.ChatType == ChatType.Groupchat)
        {
            var trimmedName = chatCreateDto.Name?.Trim();
            var trimmedDescription = chatCreateDto.Description?.Trim();

            if (string.IsNullOrWhiteSpace(trimmedName))
                throw new ArgumentException("Bei einer Gruppe muss zwingend ein Gruppenname angegeben werden!");

            if (trimmedName.Length > 50)
                throw new ArgumentException("Der Gruppenname darf maximal 50 Zeichen haben!");

            if (trimmedDescription?.Length > 250)
                throw new ArgumentException("Die Gruppenbeschreibung darf maximal 250 Zeichen haben!");

            newChat.Name = trimmedName;
            newChat.Description = string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription;

            var userIds = chatUsers.Select(u => u.UserId).ToList();

            if (userIds.Contains(creatorId))
                throw new ArgumentException("Der Ersteller ist bereits automatisch Mitglied der Gruppe!");

            var users = await db.User
                .Where(u => userIds.Contains(u.UserId))
                .ToListAsync(cancellationToken);

            if (users.Count != userIds.Count)
                throw new ArgumentException("Es wurden nicht alle angegebenen Benutzer gefunden!");

            foreach (var user in users)
            {
                if (creator.Role == UserRole.Student && user.Role == UserRole.Employee)
                    throw new ArgumentException("Ein Schüler darf keinen Lehrer zu einem Gruppenchat hinzufügen");

                newChat.UserChats.Add(new UserChat
                {
                    User = user,
                    IsAdmin = false
                });
            }
        }
        else
        {
            throw new ArgumentException("Ungültiger Chattyp übergeben!");
        }

        // Damit wenn eine SaveChangesAsync durchläuft, aber die andere nicht, beide nicht gespeichert werden!
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.Chat.AddAsync(newChat, cancellationToken);

            var changedLines = await db.SaveChangesAsync(cancellationToken);
            if (changedLines == 0)
                throw new Exception("Unerwarteter Fehler beim Speichern des Chats!");

            var messageDto = await messageService.CreateSystemMessage(newChat.ChatId,
                $"{creator.FirstName} {creator.LastName} hat den Chat erstellt.", cancellationToken);

            newChat.LastMessageId = messageDto.MessageId;

            changedLines = await db.SaveChangesAsync(cancellationToken);

            if (changedLines == 0)
                throw new Exception("Unerwarteter Fehler beim Speichern der Systemnachricht!");

            await transaction.CommitAsync(cancellationToken);

            var displayName = newChat.ChatType == ChatType.Groupchat
                ? newChat.Name!
                : $"{otherUser!.FirstName} {otherUser.LastName}";

            return new ChatDto(newChat.ChatId, displayName, newChat.Description, newChat.ChatType,
                messageDto.MessageId,
                messageDto.Content,
                messageDto.SenderName,
                messageDto.SentAt,
                newChat.CreatedAt,
                newChat.IsSystemArchived,
                false,
                otherUser?.UserId);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new Exception("Unerwarteter Fehler beim Speichern des Chats!");
        }
    }

    /// <summary>
    /// Entfernt den aufrufenden Benutzer aus einer Gruppe und befördert bei Bedarf automatisch ein neues Admin-Mitglied.
    /// </summary>
    /// <param name="chatId">ID des zu verlassenden Gruppenchats.</param>
    /// <param name="senderId">ID des austretenden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Erzeugte Austritts- und eventuelle automatische Beförderungsnachricht.</returns>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein normaler Gruppenchat oder vom System archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern des Austritts.</exception>
    public async Task<ChatLeaveResultDto> LeaveChat(Guid chatId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        var userChat = await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, true, false, true, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.UserChat.Remove(userChat);

        int changedLines;
        // Überlegung ob Chat dann noch existieren soll aber ohne Schreibrechte
        if (!await db.UserChat.AnyAsync(uc => uc.ChatId == chatId && uc.UserId != senderId, cancellationToken))
        {
            userChat.Chat.LastMessageId = null;
            await db.SaveChangesAsync(cancellationToken);

            await db.MessageAttachment
                .Where(a => a.ChatId == userChat.Chat.ChatId)
                .ExecuteDeleteAsync(cancellationToken);

            db.Chat.Remove(userChat.Chat);

            changedLines = await db.SaveChangesAsync(cancellationToken);
            if (changedLines == 0)
                throw new Exception("Unerwarteter Fehler beim Verlassen des Chats!");

            await transaction.CommitAsync(cancellationToken);

            return new ChatLeaveResultDto(null);
        }

        var sender = await userService.GetUser(senderId, cancellationToken);
        var messageDto = await messageService.CreateSystemMessage(chatId,
            $"{sender.FirstName} {sender.LastName} hat die Gruppe verlassen.", cancellationToken);

        MessageDto? promotionMessage = null;
        Guid? newAdminId = null;
        if (userChat.IsAdmin)
        {
            var adminLeft =
                await db.UserChat.FirstOrDefaultAsync(uc => uc.ChatId == chatId && uc.IsAdmin && uc.UserId != senderId,
                    cancellationToken);

            if (adminLeft is null)
            {
                var firstUserInChat = await db.UserChat
                    .Include(uc => uc.User)
                    .OrderByDescending(uc => uc.User.Role)
                    .ThenBy(uc => uc.JoinedAt)
                    .FirstAsync(uc => uc.ChatId == chatId && uc.UserId != senderId, cancellationToken);
                firstUserInChat.IsAdmin = true;

                promotionMessage = await messageService.CreateSystemMessage(chatId,
                    $"{firstUserInChat.User.FirstName} {firstUserInChat.User.LastName} wurde automatisch befördert.",
                    cancellationToken);
                newAdminId = firstUserInChat.UserId;
            }
        }

        changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Verlassen des Chats!");

        await transaction.CommitAsync(cancellationToken);

        return new ChatLeaveResultDto(messageDto, promotionMessage, newAdminId);
    }

    /// <summary>
    /// Entfernt ein Mitglied durch einen Gruppen-Admin aus dem Chat.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu entfernenden Mitglieds.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Die erzeugte Systemnachricht über das Entfernen.</returns>
    /// <exception cref="ArgumentException">Selbst-Entfernung oder Ziel-Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Entfernen des Benutzers.</exception>
    public async Task<MessageDto> RemoveUserFromChat(Guid chatId, Guid userId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        if (userId == senderId)
            throw new ArgumentException("Man kann sich nicht selbst aus der Gruppe entfernen!");

        await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, true, true, false, cancellationToken);

        var targetUserChat = await db.UserChat
            .FirstOrDefaultAsync(uc => uc.ChatId == chatId && uc.UserId == userId, cancellationToken);

        if (targetUserChat is null)
            throw new ArgumentException("Ziel-Benutzer nicht gefunden oder nicht Mitglied des Chats!");

        db.UserChat.Remove(targetUserChat);

        var user = await userService.GetUser(userId, cancellationToken);
        var sender = await userService.GetUser(senderId, cancellationToken);
        var messageDto = await messageService.CreateSystemMessage(chatId,
            $"{user.FirstName} {user.LastName} wurde von {sender.FirstName} {sender.LastName} aus der Gruppe entfernt.",
            cancellationToken);

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Entfernen des Benutzers aus dem Chat!");

        return messageDto;
    }

    /// <summary>
    /// Löscht einen Gruppenchat samt zugehörigen Nachrichten und Dateianhängen.
    /// </summary>
    /// <param name="chatId">ID des zu löschenden Chats.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Löschen des Chats.</exception>
    public async Task DeleteChat(Guid chatId, Guid senderId, CancellationToken cancellationToken = default)
    {
        var userChat = await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, true, true, false, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        userChat.Chat.LastMessageId = null;
        await db.SaveChangesAsync(cancellationToken);

        await db.MessageAttachment
            .Where(a => a.ChatId == userChat.Chat.ChatId)
            .ExecuteDeleteAsync(cancellationToken);

        db.Chat.Remove(userChat.Chat);

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Löschen des Chats!");

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Verleiht einem Chat-Mitglied Admin-Rechte innerhalb der Gruppe.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu befördernden Mitglieds.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Die erzeugte Systemnachricht über die Beförderung.</returns>
    /// <exception cref="ArgumentException">Selbst-Beförderung, Ziel nicht gefunden oder Ziel ist bereits Admin.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der Beförderung.</exception>
    public async Task<MessageDto> PromoteUser(Guid chatId, Guid userId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        if (userId == senderId)
            throw new ArgumentException("Man kann sich nicht selbst zum Admin befördern!");

        await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, true, true, false, cancellationToken);

        var targetUserChat = await db.UserChat
            .FirstOrDefaultAsync(uc => uc.ChatId == chatId && uc.UserId == userId, cancellationToken);

        if (targetUserChat is null)
            throw new ArgumentException("Ziel-Benutzer nicht gefunden oder nicht Mitglied des Chats!");

        if (targetUserChat.IsAdmin)
            throw new ArgumentException("Benutzer ist bereits Administrator!");

        targetUserChat.IsAdmin = true;

        var user = await userService.GetUser(userId, cancellationToken);
        var sender = await userService.GetUser(senderId, cancellationToken);
        var messageDto = await messageService.CreateSystemMessage(chatId,
            $"{user.FirstName} {user.LastName} wurde von {sender.FirstName} {sender.LastName} befördert.",
            cancellationToken);


        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Speichern der Beförderung!");

        return messageDto;
    }

    /// <summary>
    /// Entzieht einem Gruppen-Admin innerhalb des Chats die Admin-Rechte.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu degradierenden Mitglieds.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Die erzeugte Systemnachricht über die Degradierung.</returns>
    /// <exception cref="ArgumentException">Selbst-Degradierung, Ziel nicht gefunden oder Ziel hat keine Admin-Rechte.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der Degradierung.</exception>
    public async Task<MessageDto> DemoteUser(Guid chatId, Guid userId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        if (userId == senderId)
            throw new ArgumentException(
                "Der Sender kann sich nicht selbst degradieren!"); // Überlegung, ob er das dürfen sollte?

        await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, true, true, false, cancellationToken);

        var targetUserChat = await db.UserChat
            .FirstOrDefaultAsync(uc => uc.ChatId == chatId && uc.UserId == userId, cancellationToken);

        if (targetUserChat is null)
            throw new ArgumentException("Ziel-Benutzer nicht gefunden oder nicht Mitglied des Chats!");

        if (!targetUserChat.IsAdmin)
            throw new ArgumentException("Benutzer hat bereits keine Administrator-Rechte!");

        targetUserChat.IsAdmin = false;

        var user = await userService.GetUser(userId, cancellationToken);
        var sender = await userService.GetUser(senderId, cancellationToken);
        var messageDto = await messageService.CreateSystemMessage(chatId,
            $"{user.FirstName} {user.LastName} wurde von {sender.FirstName} {sender.LastName} degradiert.",
            cancellationToken);

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Speichern der Degradierung!");

        return messageDto;
    }

    /// <summary>
    /// Fügt bis zur maximalen Gruppengröße von 50 Mitgliedern neue Benutzer zu einer Gruppe hinzu.
    /// </summary>
    /// <param name="chatUsersAddDto">Liste der hinzuzufügenden Benutzer-IDs.</param>
    /// <param name="chatId">ID des Ziel-Gruppenchats.</param>
    /// <param name="senderId">ID des einladenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Für jeden hinzugefügten Benutzer das Mitglieder-DTO samt Systemnachricht.</returns>
    /// <exception cref="ArgumentException">Leere Auswahl, Selbst-Einladung, unbekannte oder bereits enthaltene Benutzer oder Schüler lädt Lehrer ein.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Mitgliederlimit von 50 wird überschritten, kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der neuen Mitglieder.</exception>
    public async Task<IReadOnlyCollection<ChatUsersAddResponseDto>> AddUsersToChat(ChatUsersAddDto chatUsersAddDto,
        Guid chatId, Guid senderId, CancellationToken cancellationToken = default)
    {
        var distinctUserIds = chatUsersAddDto.UserIds.Distinct().ToList();
        if (distinctUserIds.Count == 0)
            throw new ArgumentException("Es muss mindestens ein Benutzer angegeben werden!");

        if (distinctUserIds.Contains(senderId))
            throw new ArgumentException("Der Sender kann sich nicht selbst zu einem Chat hinzufügen!");

        await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, true, true, false, cancellationToken);

        var users = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s != null ? s.Class : null)
            .Where(u => distinctUserIds.Contains(u.UserId))
            .ToListAsync(cancellationToken);

        if (users.Count != distinctUserIds.Count)
            throw new ArgumentException("Benutzer nicht gefunden!");

        var userIdsAlreadyInChat = await db.UserChat
            .AsNoTracking()
            .Where(uc => uc.ChatId == chatId && distinctUserIds.Contains(uc.UserId))
            .Select(uc => uc.UserId)
            .ToListAsync(cancellationToken);

        if (userIdsAlreadyInChat.Count > 0)
            throw new ArgumentException("Mindestens ein Benutzer ist schon Mitglied des Chats!");

        var currentMemberCount = await db.UserChat.CountAsync(uc => uc.ChatId == chatId, cancellationToken);
        if (currentMemberCount + users.Count > 50)
            throw new InvalidOperationException("Das Limit von 50 Mitglieder wird überschritten!");

        var sender = await userService.GetUser(senderId, cancellationToken);

        ICollection<ChatUsersAddResponseDto> chatUsersAddResponseDtos = [];

        foreach (var user in users)
        {
            if (sender.Role == UserRole.Student && user.Role == UserRole.Employee)
                throw new ArgumentException("Schüler dürfen keine Lehrer zu Chats hinzufügen!");

            var newUserChat = new UserChat()
            {
                User = user,
                ChatId = chatId,
                IsAdmin = false
            };

            db.UserChat.Add(newUserChat);

            var messageDto = await messageService.CreateSystemMessage(chatId,
                $"{user.FirstName} {user.LastName} wurde von {sender.FirstName} {sender.LastName} hinzugefügt.",
                cancellationToken);

            var chatUserAddResponseDto = new ChatUsersAddResponseDto(
                new UserOnChatInfoDto(user.UserId, user.FirstName, user.LastName, user.Role, newUserChat.IsAdmin,
                    user.Student is { Class: not null } ? user.Student.Class.ClassName : ""),
                messageDto);

            chatUsersAddResponseDtos.Add(chatUserAddResponseDto);
        }

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Hinzufügen der Benutzer!");

        return chatUsersAddResponseDtos.ToList().AsReadOnly();
    }

    /// <summary>
    /// Speichert eine hochgeladene Datei bis maximal 10 MB vorläufig als Anhang im Chat.
    /// </summary>
    /// <param name="chatId">ID des Ziel-Chats.</param>
    /// <param name="senderId">ID des hochladenden Mitglieds.</param>
    /// <param name="fileStream">Datenstrom mit dem Dateiinhalt.</param>
    /// <param name="fileName">Ursprünglicher Dateiname.</param>
    /// <param name="contentType">MIME-Typ der Datei.</param>
    /// <param name="fileSize">Dateigröße in Bytes.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Uploads.</param>
    /// <returns>Metadaten des gespeicherten Dateianhangs.</returns>
    /// <exception cref="ArgumentException">Datei ist leer, größer als 10 MB oder Dateiname über 255 Zeichen.</exception>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="InvalidOperationException">Chat ist archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern des Dateianhangs.</exception>
    public async Task<MessageAttachmentDto> UploadAttachment(Guid chatId, Guid senderId, Stream fileStream,
        string fileName,
        string contentType, long fileSize,
        CancellationToken cancellationToken = default)
    {
        if (fileSize <= 0)
            throw new ArgumentException("Die Datei ist leer!");

        if (fileSize > 10 * 1024 * 1024)
            throw new ArgumentException("Die Datei darf maximal 10 MB groß sein!");

        if (fileName.Length > 255)
            throw new ArgumentException("Der Dateiname darf maximal 255 Zeichen betragen!");

        await db.UserChat.GetAuthorizedUserChat(chatId, senderId, cancellationToken: cancellationToken);

        using var memoryStream = new MemoryStream();
        await fileStream.CopyToAsync(memoryStream, cancellationToken);

        var attachment = new MessageAttachment()
        {
            AttachmentId = Guid.NewGuid(),
            FileName = fileName,
            FileSize = fileSize,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            Data = memoryStream.ToArray(),
            MessageId = null,
            ChatId = chatId,
            UserId = senderId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        await db.MessageAttachment.AddAsync(attachment, cancellationToken);
        var changedLines = await db.SaveChangesAsync(cancellationToken);

        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Upload der Datei!");

        return new MessageAttachmentDto(attachment.AttachmentId, attachment.FileName, attachment.FileSize,
            attachment.ContentType);
    }

    /// <summary>
    /// Lädt einen Dateianhang für berechtigte Chat-Mitglieder aus der Datenbank.
    /// </summary>
    /// <param name="chatId">ID des zugehörigen Chats.</param>
    /// <param name="attachmentId">Eindeutige ID des Dateianhangs.</param>
    /// <param name="senderId">ID des anfordernden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Ladevorgangs.</param>
    /// <returns>Dateiinhalt, Content-Type und Dateiname des Anhangs.</returns>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="KeyNotFoundException">Dateianhang wurde in diesem Chat nicht gefunden.</exception>
    public async Task<MessageAttachmentFileDto> GetAttachment(Guid chatId, Guid attachmentId,
        Guid senderId, CancellationToken cancellationToken = default)
    {
        var userInChat = await db.UserChat
            .AnyAsync(uc => uc.ChatId == chatId && uc.UserId == senderId, cancellationToken);

        if (!userInChat)
            throw new UnauthorizedAccessException("Benutzer ist nicht Mitglied des Chats!");

        var attachment = await db.MessageAttachment
            .AsNoTracking()
            .Where(a => a.AttachmentId == attachmentId && a.ChatId == chatId)
            .Select(a => new MessageAttachmentFileDto(a.Data, a.ContentType, a.FileName))
            .FirstOrDefaultAsync(cancellationToken);

        if (attachment is null)
            throw new KeyNotFoundException("Datei nicht gefunden!");

        return attachment;
    }

    /// <summary>
    /// Archiviert einen Chat persönlich für den Benutzer oder hebt die Archivierung wieder auf.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="senderId">ID des Benutzers.</param>
    /// <param name="archive">True zum Archivieren, false zum Entarchivieren.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="InvalidOperationException">Chat ist bereits vom System archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Aktualisieren des Archivierungsstatus.</exception>
    public async Task ArchiveChat(Guid chatId, Guid senderId, bool archive,
        CancellationToken cancellationToken = default)
    {
        var userChat = await db.UserChat
            .GetAuthorizedUserChat(chatId, senderId, false, false, true, cancellationToken);

        if (userChat.IsArchived == archive)
            return;

        userChat.IsArchived = archive;

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Archivieren des Chats!");
    }
}