using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Schulmessenger.Api.Extensions;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Interfaces.Services;

namespace Schulmessenger.Api.Controllers;

/// <summary>
/// Stellt Endpunkte zum Laden und Löschen von Chatnachrichten bereit.
/// </summary>
[Authorize(Roles = "Student, Employee")]
[ApiController]
[Route("api/[controller]")]
public class MessageController(IMessageService messageService, IHubContext<SchulmessengerHub> schulmessengerHub)
    : ControllerBase
{
    /// <summary>
    /// Gibt den Nachrichtenverlauf eines Chats für den angemeldeten Benutzer zurück.
    /// </summary>
    /// <param name="chatId">ID des Chats.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit der chronologischen Nachrichtenliste.</returns>
    [HttpGet("{chatId}")]
    public async Task<IActionResult> GetMessages(Guid chatId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        return Ok(await messageService.GetMessages(chatId, senderId, cancellationToken));
    }

    /// <summary>
    /// Löscht eine Nachricht und informiert die übrigen Chat-Mitglieder über SignalR.
    /// </summary>
    /// <param name="messageId">ID der zu löschenden Nachricht.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>HTTP 200 OK mit der als gelöscht markierten Nachricht.</returns>
    [HttpDelete("{messageId}")]
    public async Task<IActionResult> DeleteMessage(Guid messageId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var connectionId = Request.GetConnectionId();
        var deletedMessage = await messageService.DeleteMessage(messageId, senderId, cancellationToken);

        await schulmessengerHub.Clients.GroupExcept(deletedMessage.ChatId.ToString(),connectionId )
            .SendAsync("ReceiveDeletedMessage", deletedMessage, cancellationToken);

        return Ok(deletedMessage);
    }
}