using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle zum Laden, Erstellen von Systemhinweisen und Löschen von Chatnachrichten.
/// </summary>
public interface IMessageService
{
    /// <summary>
    /// Lädt alle Nachrichten eines Chats chronologisch für ein berechtigtes Mitglied.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="senderId">ID des anfragenden Chat-Mitglieds.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Chronologisch sortierte Nachrichtenliste inklusive Anhängen.</returns>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des angegebenen Chats.</exception>
    public Task<IReadOnlyList<MessageDto>> GetMessages(Guid chatId, Guid senderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fügt dem Chat eine Systemnachricht hinzu und aktualisiert die letzte Chat-Nachricht.
    /// </summary>
    /// <param name="chatId">ID des Ziel-Chats.</param>
    /// <param name="content">Textinhalt der Systemnachricht.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>DTO der neu erzeugten Systemnachricht.</returns>
    /// <exception cref="Exception">Ziel-Chat wurde nicht gefunden.</exception>
    public Task<MessageDto> CreateSystemMessage(Guid chatId, string content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Markiert eine Nachricht als gelöscht und entfernt zugehörige Dateianhänge.
    /// </summary>
    /// <param name="messageId">Eindeutige ID der Nachricht.</param>
    /// <param name="senderId">ID des löschenden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>Aktualisiertes Nachrichten-DTO mit Löschhinweis.</returns>
    /// <exception cref="KeyNotFoundException">Nachricht wurde nicht gefunden.</exception>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist nicht zum Löschen berechtigt.</exception>
    /// <exception cref="InvalidOperationException">Systemnachricht, bereits gelöscht oder archivierter Chat.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der Löschung.</exception>
    public Task<MessageDto> DeleteMessage(Guid messageId, Guid senderId, CancellationToken cancellationToken = default);
}