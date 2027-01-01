using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Interfaces.Services;

namespace Schulmessenger.Api.Controllers;

/// <summary>
/// Stellt administrative Endpunkte für Statistiken, Bereinigungen und Klassensynchronisation bereit.
/// </summary>
[Authorize(Roles = "Administrator")]
[ApiController]
[Route("api/[controller]")]
public class AdminController(IAdminService adminService, IHubContext<SchulmessengerHub> schulmessengerHub)
    : ControllerBase
{
    /// <summary>
    /// Gibt aktuelle Admin-Statistiken zu Nachrichten, Benutzern und verwaisten Dateien zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit den aktuellen Statistiken.</returns>
    [HttpGet("stats")]
    public async Task<IActionResult> GetAdminStats(CancellationToken cancellationToken)
    {
        var adminStats = await adminService.GetAdminStats(cancellationToken);
        return Ok(adminStats);
    }

    /// <summary>
    /// Listet verwaiste Dateianhänge auf, die keiner Nachricht zugeordnet sind.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit der Liste verwaister Anhänge.</returns>
    [HttpGet("attachments/orphaned")]
    public async Task<IActionResult> GetOrphanedAttachments(CancellationToken cancellationToken)
    {
        var orphanedMessageAttachments = await adminService.GetOrphanedMessageAttachments(cancellationToken);
        return Ok(orphanedMessageAttachments);
    }

    /// <summary>
    /// Entfernt verwaiste Dateianhänge dauerhaft aus der Datenbank.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Löschvorgangs.</param>
    /// <returns>HTTP 200 OK mit der Anzahl gelöschter Anhänge.</returns>
    [HttpDelete("attachments/orphaned")]
    public async Task<IActionResult> DeleteOrphanedAttachments(CancellationToken cancellationToken)
    {
        var countDeletedAttachments = await adminService.DeleteOrphanedMessageAttachments(cancellationToken);
        return Ok(countDeletedAttachments);
    }

    /// <summary>
    /// Ermittelt alle inaktiven Benutzer, die nicht mehr im LDAP vorhanden sind.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit der Liste inaktiver Benutzer.</returns>
    [HttpGet("users/inactive")]
    public async Task<IActionResult> GetInactiveUsers(CancellationToken cancellationToken)
    {
        var inactiveUsers = await adminService.GetInactiveUsers(cancellationToken);
        return Ok(inactiveUsers);
    }

    /// <summary>
    /// Löscht alle erkannten inaktiven Benutzer aus dem System.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Bereinigung.</param>
    /// <returns>HTTP 200 OK mit der Anzahl gelöschter Benutzer.</returns>
    [HttpDelete("users/inactive")]
    public async Task<IActionResult> DeleteInactiveUsers(CancellationToken cancellationToken)
    {
        var countDeletedUsers = await adminService.DeleteInactiveUsers(cancellationToken);
        return Ok(countDeletedUsers);
    }

    /// <summary>
    /// Synchronisiert Klassen sowie Klassengruppen und informiert betroffene Chats live über SignalR.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Synchronisation.</param>
    /// <returns>HTTP 200 OK mit den erstellten Klassen und geänderten Klassengruppen.</returns>
    [HttpPost("classgroups/sync")]
    public async Task<IActionResult> SyncClassGroups(CancellationToken cancellationToken)
    {
        var syncResult = await adminService.SyncClassGroups(cancellationToken);

        foreach (var systemMessage in syncResult.SystemMessages)
        {
            await schulmessengerHub.Clients.Group(systemMessage.ChatId.ToString())
                .SendAsync("ReceiveMessage", systemMessage, cancellationToken);
        }

        foreach (var archivedChatId in syncResult.ArchivedChatIds)
        {
            await schulmessengerHub.Clients.Group(archivedChatId.ToString())
                .SendAsync("ChatSystemArchived", archivedChatId, cancellationToken);
        }

        return Ok(syncResult.AdminClassGroupSyncResultDto);
    }
}