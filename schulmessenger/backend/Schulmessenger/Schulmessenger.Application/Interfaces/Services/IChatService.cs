using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle für Chat-Verwaltung, Gruppenfunktionen, Mitgliederrechte und Dateianhänge.
/// </summary>
public interface IChatService
{
    /// <summary>
    /// Lädt die Details eines einzelnen Chats für ein Mitglied.
    /// </summary>
    /// <param name="chatId">Eindeutige ID des gesuchten Chats.</param>
    /// <param name="senderId">ID des abrufenden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Die Chat-Daten für die Anzeige im Frontend.</returns>
    /// <exception cref="ArgumentException">Chat wurde für diesen Benutzer nicht gefunden.</exception>
    public Task<ChatDto> GetChat(Guid chatId, Guid senderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lädt alle Chats eines Benutzers sortiert nach der letzten Aktivität.
    /// </summary>
    /// <param name="userId">ID des angemeldeten Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Sortierte Liste aller Chats des Benutzers.</returns>
    public Task<IReadOnlyList<ChatDto>> GetChats(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gibt alle Mitglieder eines Chats inklusive Rolle und Klasseninfo sortiert zurück.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="senderId">ID des abrufenden Chat-Mitglieds.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Sortierte Liste der Chat-Mitglieder.</returns>
    /// <exception cref="ArgumentException">Benutzer oder Chat nicht gefunden bzw. Benutzer ist kein Mitglied.</exception>
    public Task<IReadOnlyCollection<UserOnChatInfoDto>> GetChatUsers(Guid chatId, Guid senderId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Erstellt einen neuen Direkt- oder Gruppenchat inklusive Start-Systemnachricht.
    /// </summary>
    /// <param name="chatCreateDto">Daten für den neuen Chat.</param>
    /// <param name="creatorId">ID des Benutzers, der den Chat anlegt.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Speichervorgangs.</param>
    /// <returns>Der neu erstellte Chat inklusive initialer Systemnachricht.</returns>
    /// <exception cref="ArgumentException">Ungültige Eingaben, doppelter Direktchat oder Rollenkonflikt.</exception>
    /// <exception cref="Exception">Unerwarteter Datenbankfehler beim Speichern.</exception>
    public Task<ChatDto?> CreateChat(ChatCreateDto chatCreateDto, Guid creatorId,
        CancellationToken cancellationToken = default);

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
    public Task<ChatLeaveResultDto>
        LeaveChat(Guid chatId, Guid senderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Entfernt ein Mitglied durch einen Gruppen-Admin aus dem Chat.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu entfernenden Mitglieds.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Die erzeugte Systemnachricht über das Entfernen.</returns>
    /// <exception cref="ArgumentException">Selbst-Entfernung oder Ziel-Benutzer ist kein Mitglied.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Entfernen.</exception>
    public Task<MessageDto> RemoveUserFromChat(Guid chatId, Guid userId, Guid senderId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Löscht einen Gruppenchat samt zugehörigen Nachrichten und Dateianhängen.
    /// </summary>
    /// <param name="chatId">ID des zu löschenden Chats.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Löschen.</exception>
    public Task DeleteChat(Guid chatId, Guid senderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verleiht einem Chat-Mitglied Admin-Rechte innerhalb der Gruppe.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu befördernden Mitglieds.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Die erzeugte Systemnachricht über die Beförderung.</returns>
    /// <exception cref="ArgumentException">Selbst-Beförderung, Ziel nicht gefunden oder bereits Admin.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern.</exception>
    public Task<MessageDto> PromoteUser(Guid chatId, Guid userId, Guid senderId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Entzieht einem Gruppen-Admin innerhalb des Chats die Admin-Rechte.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu degradierenden Mitglieds.</param>
    /// <param name="senderId">ID des ausführenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Die erzeugte Systemnachricht über die Degradierung.</returns>
    /// <exception cref="ArgumentException">Selbst-Degradierung, Ziel nicht gefunden oder kein Admin.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Chat ist kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern.</exception>
    public Task<MessageDto> DemoteUser(Guid chatId, Guid userId, Guid senderId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fügt bis zur maximalen Gruppengröße von 50 Mitgliedern neue Benutzer zu einer Gruppe hinzu.
    /// </summary>
    /// <param name="chatUsersAddDto">Liste der hinzuzufügenden Benutzer-IDs.</param>
    /// <param name="chatId">ID des Ziel-Gruppenchats.</param>
    /// <param name="senderId">ID des einladenden Gruppen-Admins.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>Für jeden hinzugefügten Benutzer das Mitglieder-DTO samt Systemnachricht.</returns>
    /// <exception cref="ArgumentException">Ungültige Benutzerauswahl oder Schüler lädt Lehrer ein.</exception>
    /// <exception cref="UnauthorizedAccessException">Aufrufer ist kein Gruppen-Admin.</exception>
    /// <exception cref="InvalidOperationException">Limit von 50 Mitgliedern überschritten, kein Gruppenchat oder archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern.</exception>
    public Task<IReadOnlyCollection<ChatUsersAddResponseDto>> AddUsersToChat(ChatUsersAddDto chatUsersAddDto,
        Guid chatId, Guid senderId, CancellationToken cancellationToken = default);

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
    /// <exception cref="ArgumentException">Datei leer, größer als 10 MB oder Dateiname über 255 Zeichen.</exception>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="InvalidOperationException">Chat ist archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern.</exception>
    public Task<MessageAttachmentDto> UploadAttachment(Guid chatId, Guid senderId, Stream fileStream, string fileName,
        string contentType,
        long fileSize, CancellationToken cancellationToken = default);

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
    public Task<MessageAttachmentFileDto> GetAttachment(Guid chatId, Guid attachmentId, Guid senderId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Archiviert einen Chat persönlich für den Benutzer oder hebt die Archivierung wieder auf.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="senderId">ID des Benutzers.</param>
    /// <param name="archive">True zum Archivieren, false zum Entarchivieren.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des Chats.</exception>
    /// <exception cref="InvalidOperationException">Chat ist bereits vom System archiviert.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern.</exception>
    public Task ArchiveChat(Guid chatId, Guid senderId, bool archive, CancellationToken cancellationToken = default);
}