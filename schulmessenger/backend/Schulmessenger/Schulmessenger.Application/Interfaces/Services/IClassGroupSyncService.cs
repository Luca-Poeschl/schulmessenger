using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle für den Abgleich von Klassen und Klassengruppen-Chats.
/// </summary>
public interface IClassGroupSyncService
{
    /// <summary>
    /// Archiviert Klassenchats vergangener Schuljahre und legt fehlende Klassen sowie aktuelle Klassenchats an.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Synchronisationslaufs.</param>
    /// <returns>Systemnachrichten, IDs archivierter Chats und Admin-Ergebnisdaten.</returns>
    /// <exception cref="InvalidOperationException">KlaTappService hat keine aktiven Klassen zurückgegeben.</exception>
    public Task<ClassGroupSyncResultDto> SyncClassGroups(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ordnet einen Schüler beim Login der passenden Klasse samt Klassengruppe zu und aktualisiert alte Mitgliedschaften.
    /// </summary>
    /// <param name="user">Anzumeldendes Benutzerobjekt.</param>
    /// <param name="rawClassName">Aus LDAP gelesener Klassenname oder null.</param>
    /// <param name="isNewUser">Gibt an, ob der Benutzer gerade neu angelegt wurde.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbankabfragen.</param>
    /// <returns>Vorgemerkte Systemnachrichten für Eintritts-, Austritts- oder Gruppenerstellungs-Hinweise.</returns>
    public Task<IReadOnlyCollection<PendingSystemMessage>> SyncClassAndClassGroup(User user, string? rawClassName, bool isNewUser, CancellationToken cancellationToken = default);
}