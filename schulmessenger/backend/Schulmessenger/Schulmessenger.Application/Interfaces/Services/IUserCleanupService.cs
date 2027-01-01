namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle zur automatischen oder manuellen Bereinigung ausgetretener Benutzer.
/// </summary>
public interface IUserCleanupService
{
    /// <summary>
    /// Löscht inaktive Nicht-Admin-Benutzer nach Sicherheitsprüfung der Löschquote und gibt die Anzahl zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der LDAP- und Datenbankoperation.</param>
    /// <returns>Anzahl der tatsächlich gelöschten Benutzer.</returns>
    public Task<int> CleanupDeletedUsers(CancellationToken cancellationToken = default);
}