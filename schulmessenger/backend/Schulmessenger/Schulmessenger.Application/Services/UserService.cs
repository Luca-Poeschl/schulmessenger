using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Stellt Such- und Abfragefunktionen für Benutzerdaten bereit.
/// </summary>
public class UserService(ISchulmessengerDbContext db) : IUserService
{
    /// <summary>
    /// Gibt alle Nicht-Admin-Benutzer sortiert nach Rolle, Klasse und Namen zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Sortierte Liste aller Chat-fähigen Benutzer.</returns>
    public async Task<IReadOnlyList<UserDto>> GetUsers(CancellationToken cancellationToken = default)
    {
        return await db.User
            .AsNoTracking()
            .Where(u => u.Role != UserRole.Administrator)
            .OrderBy(u => u.Role)
            .ThenByDescending(u => u.Student != null && u.Student.Class != null ? 1 : 0)
            .ThenByDescending(u => u.Student!.Class!.ClassName.StartsWith("BFS") ? 1 : 0)
            .ThenByDescending(u => u.Student!.Class!.ClassName)
            .ThenBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .Select(u => new UserDto(u.UserId, u.FirstName, u.LastName, u.Role,
                u.Student != null && u.Student.Class != null ? u.Student.Class.ClassName : null))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Gibt auswählbare Benutzer für Chat-Erstellung oder Gruppenbeitritt ohne eigene und bereits enthaltene Konten zurück.
    /// </summary>
    /// <param name="senderId">ID des suchenden Benutzers (wird ausgeschlossen).</param>
    /// <param name="excludedChatId">Optionale Chat-ID, deren bestehende Mitglieder ausgeschlossen werden.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Gefilterte und nach Rolle sowie Klasse sortierte Benutzerliste.</returns>
    public async Task<IReadOnlyList<UserDto>> GetFilteredUsers(Guid senderId, Guid? excludedChatId,
        CancellationToken cancellationToken = default)
    {
        var userChats = excludedChatId is not null
            ? await db.UserChat
                .AsNoTracking()
                .Where(uc => uc.ChatId == excludedChatId)
                .Select(uc => uc.UserId)
                .ToListAsync(cancellationToken)
            : [];
        
        var senderRole = await db.User
            .AsNoTracking()
            .Where(u => u.UserId == senderId)
            .Select(u => u.Role)
            .FirstOrDefaultAsync(cancellationToken);

        return await db.User
            .AsNoTracking()
            .Where(u => u.UserId != senderId && !userChats.Contains(u.UserId) && u.Role != UserRole.Administrator)
            .OrderByDescending(u => u.Role ==  senderRole ? 1 : 0)
            .ThenByDescending(u => u.Student != null && u.Student.Class != null ? 1 : 0)
            .ThenByDescending(u => u.Student!.Class!.ClassName.StartsWith("BFS") ? 1 : 0)
            .ThenByDescending(u => u.Student!.Class!.ClassName)
            .ThenBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .Select(u => new UserDto(u.UserId, u.FirstName, u.LastName, u.Role,
                u.Student != null && u.Student.Class != null ? u.Student.Class.ClassName : null))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Lädt einen einzelnen Nicht-Admin-Benutzer anhand seiner ID.
    /// </summary>
    /// <param name="userId">Eindeutige Benutzer-ID.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>DTO des gefundenen Benutzers.</returns>
    /// <exception cref="ArgumentException">Benutzer existiert nicht oder ist Administrator.</exception>
    public async Task<UserDto> GetUser(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await db.User
            .AsNoTracking()
            .Where(u => u.Role != UserRole.Administrator)
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);

        return user is null
            ? throw new ArgumentException("User nicht gefunden!")
            : new UserDto(user.UserId, user.FirstName, user.LastName, user.Role,
                user.Student != null && user.Student.Class != null ? user.Student.Class.ClassName : null);
    }

    /// <summary>
    /// Lädt mehrere Nicht-Admin-Benutzer anhand ihrer IDs.
    /// </summary>
    /// <param name="userIds">Sammlung der gewünschten Benutzer-IDs.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Liste der gefundenen Benutzer-DTOs.</returns>
    public async Task<IReadOnlyCollection<UserDto>> GetUsers(IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var users = await db.User
            .AsNoTracking()
            .Where(u => userIds.Contains(u.UserId) && u.Role != UserRole.Administrator)
            .Select(u => new UserDto(u.UserId, u.FirstName, u.LastName, u.Role,
                u.Student != null && u.Student.Class != null ? u.Student.Class.ClassName : null))
            .ToListAsync(cancellationToken);

        return users;
    }
}