using Schulmessenger.Application.Models;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle für Statistiken, Bereinigungen und manuelle Synchronisation im Admin-Bereich.
/// </summary>
public interface IAdminService
{
    /// <summary>
    /// Ermittelt aktuelle Kennzahlen zu Nachrichten, Benutzern und verwaisten Anhängen.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbank- und LDAP-Abfragen.</param>
    /// <returns>Zusammenfassung der aktuellen Admin-Statistiken.</returns>
    public Task<AdminStats> GetAdminStats(CancellationToken cancellationToken = default);

    /// <summary>
    /// Listet hochgeladene Anhänge auf, die keiner Nachricht zugeordnet sind und das Mindestalter überschreiten.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Liste der gefundenen verwaisten Dateianhänge.</returns>
    public Task<IReadOnlyCollection<MessageAttachmentDto>> GetOrphanedMessageAttachments(CancellationToken cancellationToken = default);

    /// <summary>
    /// Löscht verwaiste Dateianhänge ohne zugehörige Nachricht aus der Datenbank.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>Anzahl der gelöschten Anhänge.</returns>
    public Task<int> DeleteOrphanedMessageAttachments(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gibt alle Nicht-Admin-Benutzer zurück, die nicht mehr im aktiven LDAP-Verzeichnis enthalten sind.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Liste der als inaktiv erkannten Benutzer.</returns>
    /// <exception cref="InvalidOperationException">LDAP hat 0 aktive Benutzer zurückgegeben.</exception>
    public Task<IReadOnlyCollection<UserDto>> GetInactiveUsers(CancellationToken cancellationToken = default);

    /// <summary>
    /// Startet die Bereinigung inaktiver Benutzer aus der Datenbank.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Bereinigungslaufs.</param>
    /// <returns>Anzahl der entfernten Benutzer.</returns>
    public Task<int> DeleteInactiveUsers(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stößt die Synchronisation der Klassen und Klassengruppen manuell an.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Synchronisation.</param>
    /// <returns>Ergebnis mit Systemnachrichten, archivierten Chats und Admin-Zusammenfassung.</returns>
    public Task<ClassGroupSyncResultDto> SyncClassGroups(CancellationToken cancellationToken = default);
}