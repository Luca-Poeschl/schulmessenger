using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Schulmessenger.Api.Extensions;
using Schulmessenger.Application.Extension;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Api.Hubs;

/// <summary>
/// SignalR-Hub für Echtzeit-Nachrichtenversand und dynamisches Verwalten von Chat-Gruppen.
/// </summary>
[Authorize(Roles = "Student, Employee")]
public class SchulmessengerHub(ISchulmessengerDbContext db) : Hub
{
    /// <summary>
    /// Ordnet die neue SignalR-Verbindung beim Verbindungsaufbau automatisch allen Chats des Benutzers zu.
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User!.GetUserId();

        var chatIds = await db.User
            .AsNoTracking()
            .Where(u => u.UserId == userId)
            .SelectMany(u => u.UserChats.Select(c => c.ChatId))
            .ToListAsync();

        foreach (var chatId in chatIds)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, chatId.ToString());
        }

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Prüft Berechtigungen sowie Anhänge, speichert eine neue Nachricht in einer Transaktion und sendet sie an den Chat.
    /// </summary>
    /// <param name="chatId">ID des Ziel-Chats.</param>
    /// <param name="content">Nachrichtentext oder null bei reiner Dateinachricht.</param>
    /// <param name="tempId">Temporäre Client-ID zum Ersetzen von Pending-Nachrichten im Frontend.</param>
    /// <param name="attachmentIds">Optionale Liste zuvor hochgeladener Anhangs-IDs (maximal 10).</param>
    /// <exception cref="HubException">Keine Berechtigung, leerer Inhalt, über 4000 Zeichen, über 10 Anhänge oder ungültige bzw. bereits verwendete Anhänge.</exception>
    /// <exception cref="Exception">Unerwarteter Datenbankfehler beim Speichern der Nachricht.</exception>
    public async Task
        SendMessage(Guid chatId, string? content,
            string tempId, ICollection<Guid>? attachmentIds)
    {
        var senderId = Context.User!.GetUserId();

        UserChat userChat;
        try
        {
            userChat = await db.UserChat
                .Include(uc => uc.User)
                .GetAuthorizedUserChat(chatId, senderId);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or InvalidOperationException)
        {
            throw new HubException(e.Message);
        }

        var sender = userChat.User;
        var chat = userChat.Chat;

        var trimmedContent = content?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmedContent) && (attachmentIds is null || attachmentIds.Count == 0))
            throw new HubException("Eine Nachricht muss entweder Text oder eine Datei enthalten!");

        if (trimmedContent.Length > 4000)
            throw new HubException("Die Eingabe darf maximal 4000 Zeichen betragen!");

        if (attachmentIds is not null && attachmentIds.Count > 10)
            throw new HubException("Es dürfen maximal 10 Dateien gleichzeitig versendet werden!");

        var newMessage = new Message()
        {
            MessageId = Guid.NewGuid(),
            ChatId = chatId,
            SenderId = senderId,
            Content = trimmedContent,
            SentAt = DateTimeOffset.UtcNow
        };

        chat.LastMessage = newMessage;

        await db.Message.AddAsync(newMessage);

        List<MessageAttachmentDto> verifiedAttachments = [];
        if (attachmentIds is not null && attachmentIds.Count > 0)
        {
            attachmentIds = attachmentIds.Distinct().ToList();
            verifiedAttachments = await db.MessageAttachment
                .Where(a => attachmentIds.Contains(a.AttachmentId) && a.ChatId == chatId && a.UserId == senderId &&
                            a.MessageId == null)
                .Select(a => new MessageAttachmentDto(
                    a.AttachmentId,
                    a.FileName,
                    a.FileSize,
                    a.ContentType))
                .ToListAsync();

            if (verifiedAttachments.Count != attachmentIds.Count)
                throw new HubException("Mindestens ein Dateianhang ist ungültig!");
        }
        
        await using var transaction = await db.Database.BeginTransactionAsync();

        var changedLines = await db.SaveChangesAsync();
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Speichern der Nachricht!");

        if (verifiedAttachments.Count > 0)
        {
            // Benötigt, damit man das byte[] nicht in den Speicher lädt
            // Erst nach SaveChangesAsync, weil ExecuteUpdate einen direkten DB-Update macht
            var updatedRows = await db.MessageAttachment
                .Where(a => attachmentIds!.Contains(a.AttachmentId) && a.MessageId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.MessageId, newMessage.MessageId));

            if (updatedRows != verifiedAttachments.Count)
            {
                await transaction.RollbackAsync();
                throw new HubException("Mindestens ein Dateianhang wurde bereits verwendet oder ist ungültig!");
            }
        }

        await transaction.CommitAsync();

        await Clients.Group(chatId.ToString()).SendAsync("ReceiveMessage",
            new MessageSendDto(newMessage.ChatId, newMessage.MessageId,
                newMessage.Content,
                sender.UserId, $"{sender.FirstName} {sender.LastName}", newMessage.SentAt,
                newMessage.IsSystemMessage, newMessage.IsDeleted, tempId,
                verifiedAttachments));
    }

    /// <summary>
    /// Fügt die aktuelle Verbindung nach Berechtigungsprüfung zu einer SignalR-Chat-Gruppe hinzu.
    /// </summary>
    /// <param name="chatId">ID des Chats, dessen Gruppe beigetreten werden soll.</param>
    /// <exception cref="HubException">Aufrufender Benutzer ist kein Mitglied des Chats.</exception>
    public async Task JoinChat(Guid chatId)
    {
        var senderId = Context.User!.GetUserId();
        var isMember = await db.UserChat
            .AnyAsync(uc => uc.ChatId == chatId && uc.UserId == senderId);

        if (!isMember)
            throw new HubException("User ist nicht Mitglied der Gruppe!");

        await Groups.AddToGroupAsync(Context.ConnectionId, chatId.ToString());
    }

    /// <summary>
    /// Entfernt die aktuelle Verbindung aus einer SignalR-Chat-Gruppe.
    /// </summary>
    /// <param name="chatId">ID des Chats, dessen Gruppe verlassen werden soll.</param>
    public async Task LeaveChat(Guid chatId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, chatId.ToString());
    }
}