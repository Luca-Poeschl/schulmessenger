using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Extension;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Verwaltet das Laden, Erstellen von Systemhinweisen und Löschen von Chatnachrichten.
/// </summary>
public class MessageService(ISchulmessengerDbContext db) : IMessageService
{
    /// <summary>
    /// Lädt alle Nachrichten eines Chats chronologisch für ein berechtigtes Mitglied.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="senderId">ID des anfragenden Chat-Mitglieds.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>Chronologisch sortierte Nachrichtenliste inklusive Anhängen.</returns>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist kein Mitglied des angegebenen Chats.</exception>
    public async Task<IReadOnlyList<MessageDto>> GetMessages(Guid chatId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        var userInChat =
            await db.UserChat.AnyAsync(uc => uc.ChatId == chatId && uc.UserId == senderId, cancellationToken);

        if (!userInChat)
            throw new UnauthorizedAccessException("User ist nicht Mitglied des Chats!");

        var messageDtos = await db.Message
            .AsNoTracking()
            .Where(m => m.ChatId == chatId)
            .OrderBy(m => m.SentAt)
            .Select(m => new MessageDto(m.ChatId, m.MessageId, m.Content, m.SenderId,
                m.IsSystemMessage ? "System" :
                m.Sender != null ? $"{m.Sender.FirstName} {m.Sender.LastName}" : "Gelöschter Benutzer", m.SentAt,
                m.IsSystemMessage, m.IsDeleted,
                m.MessageAttachments.Select(a =>
                    new MessageAttachmentDto(a.AttachmentId, a.FileName, a.FileSize, a.ContentType)).ToList()))
            .ToListAsync(cancellationToken);

        return messageDtos;
    }

    /// <summary>
    /// Fügt dem Chat eine Systemnachricht hinzu und aktualisiert die letzte Chat-Nachricht.
    /// </summary>
    /// <param name="chatId">ID des Ziel-Chats.</param>
    /// <param name="content">Textinhalt der Systemnachricht.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>DTO der neu erzeugten Systemnachricht.</returns>
    /// <exception cref="Exception">Ziel-Chat wurde nicht gefunden.</exception>
    public async Task<MessageDto> CreateSystemMessage(Guid chatId, string content,
        CancellationToken cancellationToken = default)
    {
        var message = new Message()
        {
            MessageId = Guid.NewGuid(),
            ChatId = chatId,
            Content = content,
            SentAt = DateTime.UtcNow,
            IsSystemMessage = true
        };
        await db.Message.AddAsync(message, cancellationToken);

        var chat = db.Chat.Local.FirstOrDefault(c => c.ChatId == chatId);
        chat ??= await db.Chat.FirstOrDefaultAsync(c => c.ChatId == chatId, cancellationToken);
        if (chat is null)
            throw new Exception("Chat wurde nicht gefunden!");

        chat.LastMessage = message;

        return new MessageDto(message.ChatId, message.MessageId, message.Content, message.SenderId,
            "System", message.SentAt, message.IsSystemMessage, message.IsDeleted,
            message.MessageAttachments.Select(a =>
                new MessageAttachmentDto(a.AttachmentId, a.FileName, a.FileSize, a.ContentType)).ToList());
    }

    /// <summary>
    /// Markiert eine Nachricht als gelöscht und entfernt zugehörige Dateianhänge.
    /// </summary>
    /// <param name="messageId">Eindeutige ID der Nachricht.</param>
    /// <param name="senderId">ID des löschenden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>Aktualisiertes Nachrichten-DTO mit Löschhinweis.</returns>
    /// <exception cref="KeyNotFoundException">Nachricht wurde nicht gefunden.</exception>
    /// <exception cref="UnauthorizedAccessException">Benutzer ist weder Absender noch Gruppen-Admin bzw. nicht im Chat.</exception>
    /// <exception cref="InvalidOperationException">Systemnachricht, bereits gelöschte Nachricht oder archivierter Chat.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der Löschung.</exception>
    public async Task<MessageDto> DeleteMessage(Guid messageId, Guid senderId,
        CancellationToken cancellationToken = default)
    {
        var message = await db.Message
            .Include(m => m.Sender)
            .Include(m => m.MessageAttachments)
            .FirstOrDefaultAsync(m => m.MessageId == messageId, cancellationToken);

        if (message is null)
            throw new KeyNotFoundException("Nachricht wurde nicht gefunden!");

        var userChat = await db.UserChat
            .GetAuthorizedUserChat(message.ChatId, senderId, cancellationToken: cancellationToken);

        if (message.IsSystemMessage)
            throw new InvalidOperationException("Systemnachrichten können nicht gelöscht werden!");

        if (message.IsDeleted)
            throw new InvalidOperationException("Nachricht wurde bereits gelöscht!");

        if (!(message.SenderId == senderId || userChat.Chat.ChatType != ChatType.Direct && userChat.IsAdmin))
            throw new UnauthorizedAccessException(
                "Benutzer ist nicht berechtigt, in diesem Chat Nachrichten zu löschen");

        db.MessageAttachment.RemoveRange(message.MessageAttachments);

        message.IsDeleted = true;
        message.Content = "Diese Nachricht wurde gelöscht.";

        var changedLines = await db.SaveChangesAsync(cancellationToken);

        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Löschen der Nachricht!");
        
        var senderName = message.Sender != null
            ? $"{message.Sender.FirstName} {message.Sender.LastName}"
            : "Gelöschter Benutzer";

        return new MessageDto(message.ChatId, message.MessageId, message.Content, message.SenderId, senderName,
            message.SentAt, message.IsSystemMessage, message.IsDeleted,
            message.MessageAttachments.Select(a =>
                new MessageAttachmentDto(a.AttachmentId, a.FileName, a.FileSize, a.ContentType)).ToList());
    }
}