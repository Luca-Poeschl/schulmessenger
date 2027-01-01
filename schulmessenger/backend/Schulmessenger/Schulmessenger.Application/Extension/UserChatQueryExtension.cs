using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Extension;

/// <summary>
/// Erweiterungsmethoden für Berechtigungs- und Statusprüfungen bei Chat-Abfragen.
/// </summary>
public static class UserChatQueryExtension
{
    /// <summary>
    /// Lädt einen UserChat-Eintrag und prüft Mitgliedschaft, optionalen Gruppentyp, Admin-Rechte sowie Archivierungsstatus.
    /// </summary>
    /// <param name="query">Abfragebasis auf UserChat inklusive zugehörigem Chat.</param>
    /// <param name="chatId">ID des gewünschten Chats.</param>
    /// <param name="userId">ID des handelnden Benutzers.</param>
    /// <param name="requireGroupChatOnly">Erfordert einen normalen Gruppenchat (keinen Direkt- oder Klassenchat).</param>
    /// <param name="requireAdmin">Erfordert Gruppen-Admin-Rechte für den Benutzer.</param>
    /// <param name="allowPersonallyArchived">Erlaubt die Aktion auch bei persönlich archiviertem Chat.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbankabfrage.</param>
    /// <returns>Geprüfte UserChat-Entität inklusive geladenem Chat.</returns>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Chat-Mitglied oder besitzt keine erforderlichen Admin-Rechte.</exception>
    /// <exception cref="InvalidOperationException">Aktion ist für diesen Chat-Typ oder aufgrund einer Archivierung nicht zulässig.</exception>
    public static async Task<UserChat> GetAuthorizedUserChat(this IQueryable<UserChat> query, Guid chatId, Guid userId,
        bool requireGroupChatOnly = false, bool requireAdmin = false, bool allowPersonallyArchived = false,
        CancellationToken cancellationToken = default)
    {
        var userChat = await query
            .Include(uc => uc.Chat)
            .FirstOrDefaultAsync(uc => uc.ChatId == chatId && uc.UserId == userId, cancellationToken);

        if (userChat is null)
            throw new UnauthorizedAccessException("Benutzer nicht gefunden oder nicht Mitglied des Chats!");

        if (requireGroupChatOnly && userChat.Chat.ChatType != ChatType.Groupchat)
            throw new InvalidOperationException("Diese Aktion ist nur in normalen Gruppenchats möglich!");

        if (requireAdmin && !userChat.IsAdmin)
            throw new UnauthorizedAccessException("Für diese Aktion werden Admin-Rechte benötigt!");

        if (userChat.Chat.IsSystemArchived)
            throw new InvalidOperationException("Dieser Chat wurde vom System archiviert und ist schreibgeschützt!");

        if (!allowPersonallyArchived && userChat.IsArchived)
            throw new InvalidOperationException("Entarchiviere den Chat zuerst, um diese Aktion auszuführen!");

        return userChat;
    }
}