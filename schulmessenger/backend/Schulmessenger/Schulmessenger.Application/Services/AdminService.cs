using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Stellt Statistiken und Wartungsfunktionen für den Administrationsbereich bereit.
/// </summary>
public class AdminService(
    ISchulmessengerDbContext db,
    IUserCleanupService userCleanupService,
    IClassGroupSyncService classGroupSyncService,
    ILdapService ldapService,
    TimeProvider timeProvider) : IAdminService
{
    private static readonly TimeSpan OrphanedAttachmentAge = TimeSpan.FromHours(1);

    /// <summary>
    /// Ermittelt aktuelle Kennzahlen zu Nachrichten, Benutzern und verwaisten Anhängen.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbank- und LDAP-Abfragen.</param>
    /// <returns>Zusammenfassung der aktuellen Admin-Statistiken.</returns>
    public async Task<AdminStats> GetAdminStats(CancellationToken cancellationToken = default)
    {
        var cutoff = timeProvider.GetUtcNow() - OrphanedAttachmentAge;
        var localNow = timeProvider.GetLocalNow();

        var startOfDayUtc = new DateTimeOffset(localNow.Date, timeProvider.LocalTimeZone.GetUtcOffset(localNow.Date))
            .ToUniversalTime();
        var endOfDayUtc =
            new DateTimeOffset(localNow.Date.AddDays(1),
                    timeProvider.LocalTimeZone.GetUtcOffset(localNow.Date.AddDays(1)))
                .ToUniversalTime();

        var countMessagesTotal = await db.Message
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var countMessagesToday = await db.Message
            .AsNoTracking()
            .CountAsync(m => m.SentAt >= startOfDayUtc && m.SentAt < endOfDayUtc, cancellationToken);

        var orphanedFiles = await db.MessageAttachment
            .AsNoTracking()
            .Where(ma => ma.MessageId == null && ma.CreatedAt < cutoff)
            .Select(ma => ma.FileSize)
            .ToListAsync(cancellationToken);
        
        var dbUserIds = await db.User
            .AsNoTracking()
            .Where(u => u.Role != UserRole.Administrator)
            .Select(u => u.UserId)
            .ToListAsync(cancellationToken);

        int? inactiveUsersCount = null;
        try
        {
            var activeLdapGuids = ldapService.GetAllActiveObjectGuids(cancellationToken);
            if (activeLdapGuids.Count > 0)
            {
                inactiveUsersCount = dbUserIds.Count(id => !activeLdapGuids.Contains(id));
            }
        }
        catch (Exception)
        {
            // LDAP nicht erreichbar
        }

        return new AdminStats(
            countMessagesToday,
            countMessagesTotal,
            dbUserIds.Count,
            orphanedFiles.Count,
            orphanedFiles.Sum(),
            inactiveUsersCount);
    }

    /// <summary>
    /// Listet hochgeladene Anhänge auf, die keiner Nachricht zugeordnet sind und das Mindestalter überschreiten.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Liste der gefundenen verwaisten Dateianhänge.</returns>
    public async Task<IReadOnlyCollection<MessageAttachmentDto>> GetOrphanedMessageAttachments(
        CancellationToken cancellationToken = default)
    {
        var cutoff = timeProvider.GetUtcNow() - OrphanedAttachmentAge;
        var orphanedFiles = await db.MessageAttachment
            .AsNoTracking()
            .Where(ma => ma.MessageId == null && ma.CreatedAt < cutoff)
            .Select(ma => new MessageAttachmentDto(ma.AttachmentId, ma.FileName, ma.FileSize, ma.ContentType))
            .ToListAsync(cancellationToken);

        return orphanedFiles;
    }

    /// <summary>
    /// Löscht verwaiste Dateianhänge ohne zugehörige Nachricht aus der Datenbank.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>Anzahl der gelöschten Anhänge.</returns>
    public async Task<int> DeleteOrphanedMessageAttachments(
        CancellationToken cancellationToken = default)
    {
        var cutoff = timeProvider.GetUtcNow() - OrphanedAttachmentAge;

        return await db.MessageAttachment
            .Where(ma => ma.MessageId == null && ma.CreatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Gibt alle Nicht-Admin-Benutzer zurück, die nicht mehr im aktiven LDAP-Verzeichnis enthalten sind.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Liste der als inaktiv erkannten Benutzer.</returns>
    /// <exception cref="InvalidOperationException">LDAP hat 0 aktive Benutzer zurückgegeben.</exception>
    public async Task<IReadOnlyCollection<UserDto>> GetInactiveUsers(CancellationToken cancellationToken = default)
    {
        var activeLdapGuids = ldapService.GetAllActiveObjectGuids(cancellationToken);

        if (activeLdapGuids.Count == 0)
        {
            throw new InvalidOperationException("LDAP hat 0 aktive User geliefert!");
        }

        var dbUsers = await db.User
            .AsNoTracking()
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .Where(u => u.Role != UserRole.Administrator)
            .ToListAsync(cancellationToken);

        var usersToDelete = dbUsers
            .Where(u => !activeLdapGuids.Contains(u.UserId))
            .Select(u => new UserDto(u.UserId, u.FirstName, u.LastName, u.Role,
                u.Student != null && u.Student.Class != null ? u.Student.Class.ClassName : null))
            .ToList();

        return usersToDelete;
    }

    /// <summary>
    /// Startet die Bereinigung inaktiver Benutzer aus der Datenbank.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Bereinigungslaufs.</param>
    /// <returns>Anzahl der entfernten Benutzer.</returns>
    public async Task<int> DeleteInactiveUsers(CancellationToken cancellationToken = default)
    {
        return await userCleanupService.CleanupDeletedUsers(cancellationToken);
    }

    /// <summary>
    /// Stößt die Synchronisation der Klassen und Klassengruppen manuell an.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Synchronisation.</param>
    /// <returns>Ergebnis mit Systemnachrichten, archivierten Chats und Admin-Zusammenfassung.</returns>
    public async Task<ClassGroupSyncResultDto> SyncClassGroups(CancellationToken cancellationToken = default)
    {
        return await classGroupSyncService.SyncClassGroups(cancellationToken);
    }
}