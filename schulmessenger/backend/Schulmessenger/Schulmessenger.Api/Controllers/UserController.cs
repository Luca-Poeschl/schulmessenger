using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schulmessenger.Api.Extensions;
using Schulmessenger.Application.Interfaces.Services;

namespace Schulmessenger.Api.Controllers;

/// <summary>
/// Stellt Endpunkte zur Benutzersuche und Filterung für Chats bereit.
/// </summary>
[Authorize(Roles = "Student, Employee")]
[ApiController]
[Route("api/[controller]")]
public class UserController(IUserService userService) : ControllerBase
{
    /// <summary>
    /// Gibt gefilterte Benutzer zurück und schließt den Aufrufer sowie optional Mitglieder eines bestehenden Chats aus.
    /// </summary>
    /// <param name="excludedChatId">Optionale Chat-ID, deren bestehende Mitglieder herausgefiltert werden.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit der gefilterten Benutzerliste.</returns>
    [HttpGet("filtered")]
    public async Task<IActionResult> GetUsers(Guid? excludedChatId, CancellationToken cancellationToken)
    {
        var senderId = User.GetUserId();
        var users = await userService.GetFilteredUsers(senderId, excludedChatId, cancellationToken);
        return Ok(users);
    }
}