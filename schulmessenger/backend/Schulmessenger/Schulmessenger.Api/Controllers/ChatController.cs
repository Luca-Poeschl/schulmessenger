using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Net.Http.Headers;
using Schulmessenger.Api.Extensions;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;
using ContentDispositionHeaderValue = Microsoft.Net.Http.Headers.ContentDispositionHeaderValue;

namespace Schulmessenger.Api.Controllers;

/// <summary>
/// Stellt Chat-, Gruppen-, Mitglieder- und Anhangs-Endpunkte bereit und verteilt Änderungen über SignalR.
/// </summary>
[Authorize(Roles = "Student, Employee")]
[ApiController]
[Route("api/[controller]")]
public class ChatController(
    IChatService chatService,
    IHubContext<SchulmessengerHub> schulmessengerHub) : ControllerBase
{
    /// <summary>
    /// Gibt alle Chats des angemeldeten Benutzers zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit allen Chats des Benutzers.</returns>
    [HttpGet("")]
    public async Task<IActionResult> GetChats(CancellationToken cancellationToken)
    {
        return Ok(await chatService.GetChats(User.GetUserId(), cancellationToken));
    }

    /// <summary>
    /// Lädt die Mitgliederliste eines bestimmten Chats.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit der sortierten Mitgliederliste.</returns>
    [HttpGet("{chatId}/users")]
    public async Task<IActionResult> GetChatUsers(Guid chatId, CancellationToken cancellationToken)
    {
        return Ok(await chatService.GetChatUsers(chatId, User.GetUserId(), cancellationToken));
    }

    /// <summary>
    /// Erstellt einen neuen Direkt- oder Gruppenchat und benachrichtigt alle Teilnehmer über SignalR.
    /// </summary>
    /// <param name="chatCreateDto">Daten zum Erstellen des neuen Chats.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 200 OK mit dem erstellten Chat.</returns>
    /// <exception cref="ArgumentException">Erstellter Chat war null oder hat einen ungültigen Chat-Typ.</exception>
    [HttpPost]
    public async Task<IActionResult>
        CreateChat(ChatCreateDto chatCreateDto, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var createdChat = await chatService.CreateChat(chatCreateDto, senderId, cancellationToken);

        if (createdChat is null)
            throw new ArgumentException("Fehler beim Erstellen des Chats!");

        var userIds = chatCreateDto.Users.Distinct().Select(u => u.UserId.ToString()).ToList();

        if (createdChat.ChatType == ChatType.Groupchat)
        {
            userIds.Add(senderId.ToString());

            await schulmessengerHub.Clients.Users(userIds)
                .SendAsync("ReceiveNewChat", createdChat, senderId, cancellationToken);
        }
        else if (createdChat.ChatType == ChatType.Direct)
        {
            await schulmessengerHub.Clients.User(senderId.ToString())
                .SendAsync("ReceiveNewChat", createdChat, senderId, cancellationToken);

            var otherUserId = chatCreateDto.Users.Distinct().First().UserId;
            var otherUserChat = createdChat with
            {
                Name = $"{User.FindFirst("FirstName")?.Value} {User.FindFirst("LastName")?.Value}",
                OtherUserId = senderId
            };

            await schulmessengerHub.Clients.User(otherUserId.ToString())
                .SendAsync("ReceiveNewChat", otherUserChat, senderId, cancellationToken);
        }
        else
        {
            throw new ArgumentException("Ungültiger Chattyp übergeben!");
        }

        return Ok(createdChat);
    }

    /// <summary>
    /// Lässt den Benutzer eine Gruppe verlassen, entfernt seine Verbindung aus der SignalR-Gruppe und informiert die übrigen Mitglieder.
    /// </summary>
    /// <param name="chatId">ID des zu verlassenden Gruppenchats.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent nach erfolgreichem Austritt.</returns>
    [HttpDelete("{chatId}/leave")]
    public async Task<IActionResult> LeaveChat(Guid chatId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();

        var result = await chatService.LeaveChat(chatId, senderId, cancellationToken);

        await schulmessengerHub.Groups.RemoveFromGroupAsync(connectionId, chatId.ToString(), cancellationToken);

        if (result.LeaveMessage is not null)
        {
            await schulmessengerHub.Clients.Group(chatId.ToString())
                .SendAsync("ReceiveUserLeftChat", chatId, senderId, cancellationToken);

            await schulmessengerHub.Clients.Group(chatId.ToString())
                .SendAsync("ReceiveMessage", result.LeaveMessage, cancellationToken);

            if (result.PromotionMessage is not null)
            {
                await schulmessengerHub.Clients.Group(chatId.ToString())
                    .SendAsync("ReceiveMessage", result.PromotionMessage, cancellationToken);

                await schulmessengerHub.Clients.Group(chatId.ToString())
                    .SendAsync("ReceiveUserPromoted", chatId, result.NewAdminId.ToString(), cancellationToken);
            }
        }

        return NoContent();
    }

    /// <summary>
    /// Entfernt ein Mitglied aus einer Gruppe und benachrichtigt den Chat über SignalR.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu entfernenden Benutzers.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent nach erfolgreichem Entfernen.</returns>
    [HttpDelete("{chatId}/remove/{userId}")]
    public async Task<IActionResult>
        RemoveUserFromChat(Guid chatId, Guid userId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();
        var messageDto = await chatService.RemoveUserFromChat(chatId, userId, senderId, cancellationToken);

        await schulmessengerHub.Clients.GroupExcept(chatId.ToString(), connectionId)
            .SendAsync("ReceiveUserRemovedFromChat", chatId, userId, cancellationToken);

        await schulmessengerHub.Clients.Group(chatId.ToString())
            .SendAsync("ReceiveMessage", messageDto, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Löscht eine Gruppe durch einen Admin und meldet die Löschung über SignalR an andere Clients.
    /// </summary>
    /// <param name="chatId">ID des zu löschenden Gruppenchats.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>HTTP 204 NoContent nach Löschung des Chats.</returns>
    [HttpDelete("{chatId}/delete")]
    public async Task<IActionResult> DeleteChat(Guid chatId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();
        await chatService.DeleteChat(chatId, senderId, cancellationToken);

        await schulmessengerHub.Clients.GroupExcept(chatId.ToString(), connectionId)
            .SendAsync("ReceiveChatDeleted", chatId, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Befördert ein Gruppenmitglied zum Admin und verteilt die Änderung per SignalR.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu befördernden Mitglieds.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent nach erfolgreicher Beförderung.</returns>
    [HttpPatch("{chatId}/promote/{userId}")]
    public async Task<IActionResult>
        PromoteUser(Guid chatId, Guid userId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();
        var messageDto = await chatService.PromoteUser(chatId, userId, senderId, cancellationToken);

        await schulmessengerHub.Clients.GroupExcept(chatId.ToString(), connectionId)
            .SendAsync("ReceiveUserPromoted", chatId, userId, cancellationToken);

        await schulmessengerHub.Clients.Group(chatId.ToString())
            .SendAsync("ReceiveMessage", messageDto, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Stuft einen Gruppen-Admin zurück und verteilt die Änderung per SignalR.
    /// </summary>
    /// <param name="chatId">ID des Gruppenchats.</param>
    /// <param name="userId">ID des zu degradierenden Mitglieds.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent nach erfolgreicher Degradierung.</returns>
    [HttpPatch("{chatId}/demote/{userId}")]
    public async Task<IActionResult>
        DemoteUser(Guid chatId, Guid userId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();
        var messageDto = await chatService.DemoteUser(chatId, userId, senderId, cancellationToken);

        await schulmessengerHub.Clients.GroupExcept(chatId.ToString(), connectionId)
            .SendAsync("ReceiveUserDemoted", chatId, userId, cancellationToken);

        await schulmessengerHub.Clients.Group(chatId.ToString())
            .SendAsync("ReceiveMessage", messageDto, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Fügt neue Mitglieder zu einer Gruppe hinzu und sendet den Chat sowie Systemhinweise an die Beteiligten.
    /// </summary>
    /// <param name="chatId">ID des Ziel-Gruppenchats.</param>
    /// <param name="chatUsersAddDto">DTO mit den hinzuzufügenden Benutzer-IDs.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 200 OK mit den hinzugefügten Mitgliedern.</returns>
    [HttpPost("{chatId}/add")]
    public async Task<IActionResult>
        AddUser(Guid chatId, ChatUsersAddDto chatUsersAddDto, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();
        var chatUsersAddResponseDtos =
            await chatService.AddUsersToChat(chatUsersAddDto, chatId, senderId, cancellationToken);
        var chatDto = await chatService.GetChat(chatId, senderId, cancellationToken);

        foreach (var chatUserAddResponseDto in chatUsersAddResponseDtos)
        {
            await schulmessengerHub.Clients.GroupExcept(chatId.ToString(), connectionId)
                .SendAsync("ReceiveUserAdded", chatId,
                    chatUserAddResponseDto.AddedUser, cancellationToken);

            await schulmessengerHub.Clients.User(chatUserAddResponseDto.AddedUser.UserId.ToString())
                .SendAsync("ReceiveNewChat", chatDto, senderId, cancellationToken);

            await schulmessengerHub.Clients.Group(chatId.ToString())
                .SendAsync("ReceiveMessage", chatUserAddResponseDto.SystemMessage, cancellationToken);
        }

        return Ok(chatUsersAddResponseDtos.Select(c => c.AddedUser));
    }

    /// <summary>
    /// Nimmt eine hochgeladene Datei entgegen und speichert sie vorläufig als Chat-Anhang.
    /// </summary>
    /// <param name="chatId">ID des Ziel-Chats.</param>
    /// <param name="file">Hochgeladene Multipart-Datei.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Uploads.</param>
    /// <returns>HTTP 200 OK mit den gespeicherten Anhangs-Metadaten.</returns>
    /// <exception cref="ArgumentException">Die hochgeladene Datei ist leer.</exception>
    [HttpPost("{chatId}/upload")]
    [RequestSizeLimit(11 * 1024 * 1024)] // 11, weil der ganze Request gemessen wird, nicht nur die Datei an sich
    public async Task<IActionResult> UploadAttachment(Guid chatId, IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file.Length == 0) throw new ArgumentException("Datei ist leer!");

        await using var stream = file.OpenReadStream();
        var senderId = User.GetUserId();
        var result = await chatService.UploadAttachment(chatId, senderId, stream,
            file.FileName, file.ContentType, file.Length, cancellationToken);

        return Ok(result);
    }

    private static readonly HashSet<string> SafeInlineContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png",
        "image/jpeg",
        "image/gif",
        "image/webp",
        "image/bmp",
        "image/avif",
        "application/pdf"
    };

    /// <summary>
    /// Liefert einen Dateianhang für berechtigte Chat-Mitglieder entweder als Download oder sicher zur Inline-Anzeige aus.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="attachmentId">ID des gewünschten Anhangs.</param>
    /// <param name="download">Optional true, um immer einen Dateidownload zu erzwingen.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Ladevorgangs.</param>
    /// <returns>Die angeforderte Datei mit passenden Security- und Content-Disposition-Headern.</returns>
    [HttpGet("{chatId}/attachments/{attachmentId}")]
    public async Task<IActionResult> GetAttachment(Guid chatId, Guid attachmentId, bool? download,
        CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var attachment = await chatService.GetAttachment(chatId, attachmentId, senderId, cancellationToken);

        var isSafeInline = SafeInlineContentTypes.Contains(attachment.ContentType);
        Response.Headers["X-Content-Type-Options"] = "nosniff";

        if (download is not null && download.Value || !isSafeInline)
            return File(attachment.Data, attachment.ContentType, attachment.FileName);

        var contentDisposition = new ContentDispositionHeaderValue("inline");
        contentDisposition.SetHttpFileName(attachment.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = contentDisposition.ToString();

        return File(attachment.Data, attachment.ContentType);
    }

    /// <summary>
    /// Archiviert einen Chat für den angemeldeten Benutzer oder hebt die Archivierung auf.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="chatArchiveDto">Gewünschter Archivierungszustand.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent nach Aktualisierung des Status.</returns>
    [HttpPatch("{chatId}/archive")]
    public async Task<IActionResult> ArchiveChat(Guid chatId, ChatArchiveDto chatArchiveDto,
        CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();

        await chatService.ArchiveChat(chatId, senderId, chatArchiveDto.Archive, cancellationToken);

        return NoContent();
    }
}