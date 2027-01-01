using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle für Benutzerabfragen und Chat-Auswahllisten.
/// </summary>
public interface IUserService
{
    /// <summary>
    /// Gibt alle Nicht-Admin-Benutzer sortiert nach Rolle, Klasse und Namen zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Sortierte Liste aller Chat-fähigen Benutzer.</returns>
    public Task<IReadOnlyList<UserDto>> GetUsers(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gibt auswählbare Benutzer für Chat-Erstellung oder Gruppenbeitritt ohne eigene und bereits enthaltene Konten zurück.
    /// </summary>
    /// <param name="senderId">ID des suchenden Benutzers.</param>
    /// <param name="excludedChatId">Optionale Chat-ID, deren bestehende Mitglieder ausgeschlossen werden.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Gefilterte und nach Rolle sowie Klasse sortierte Benutzerliste.</returns>
    public Task<IReadOnlyList<UserDto>> GetFilteredUsers(Guid senderId, Guid? excludedChatId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lädt einen einzelnen Nicht-Admin-Benutzer anhand seiner ID.
    /// </summary>
    /// <param name="userId">Eindeutige Benutzer-ID.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>DTO des gefundenen Benutzers.</returns>
    /// <exception cref="ArgumentException">Benutzer existiert nicht oder ist Administrator.</exception>
    public Task<UserDto> GetUser(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lädt mehrere Nicht-Admin-Benutzer anhand ihrer IDs.
    /// </summary>
    /// <param name="userIds">Sammlung der gewünschten Benutzer-IDs.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Liste der gefundenen Benutzer-DTOs.</returns>
    public Task<IReadOnlyCollection<UserDto>> GetUsers(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
}