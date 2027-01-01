using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Entfernt ausgetretene Benutzer anhand des aktuellen LDAP-Bestands aus der Datenbank.
/// </summary>
public class UserCleanupService(
    ISchulmessengerDbContext db,
    ILdapService ldapService,
    ILogger<UserCleanupService> logger) : IUserCleanupService
{
    /// <summary>
    /// Löscht inaktive Nicht-Admin-Benutzer nach Sicherheitsprüfung der Löschquote und gibt die Anzahl zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der LDAP- und Datenbankoperation.</param>
    /// <returns>Anzahl der tatsächlich gelöschten Benutzer.</returns>
    public async Task<int> CleanupDeletedUsers(CancellationToken cancellationToken = default)
    {
        var activeLdapGuids = ldapService.GetAllActiveObjectGuids(cancellationToken);

        if (activeLdapGuids.Count == 0)
        {
            logger.LogError("User-Cleanup abgebrochen: LDAP hat 0 aktive User geliefert.");
            return 0;
        }

        var dbUsers = await db.User
            .Where(u => u.Role != UserRole.Administrator)
            .ToListAsync(cancellationToken);
        if (dbUsers.Count == 0)
            return 0;

        var usersToDelete = dbUsers
            .Where(u => !activeLdapGuids.Contains(u.UserId))
            .ToList();

        if (usersToDelete.Count == 0)
        {
            logger.LogInformation("User-Cleanup: Keine ausgetretenen User gefunden.");
            return 0;
        }

        var deleteRatio = (double)usersToDelete.Count / dbUsers.Count;
        if (usersToDelete.Count > 10 && deleteRatio > 0.35)
        {
            logger.LogError(
                "User-Cleanup abgebrochen: {DeleteCount} von {TotalCount} Usern ({Ratio:P0}) würden gelöscht. Bitte LDAP-Pfade prüfen.",
                usersToDelete.Count, dbUsers.Count, deleteRatio);
            return 0;
        }

        db.User.RemoveRange(usersToDelete);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("User-Cleanup abgeschlossen: {Count} User entfernt.", usersToDelete.Count);

        return usersToDelete.Count;
    }
}