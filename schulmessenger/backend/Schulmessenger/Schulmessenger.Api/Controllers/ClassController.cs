using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Schulmessenger.Application.Interfaces.Services;

namespace Schulmessenger.Api.Controllers;

/// <summary>
/// Stellt Lese-Endpunkte für verfügbare Schulklassen bereit.
/// </summary>
[Authorize(Roles = "Student, Employee")]
[ApiController]
[Route("api/[controller]")]
public class ClassController(IClassService classService) : ControllerBase
{
    /// <summary>
    /// Gibt alle vorhandenen Klassen zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Abfrage.</param>
    /// <returns>HTTP 200 OK mit allen verfügbaren Schulklassen.</returns>
    [HttpGet("")]
    public async Task<IActionResult> GetClasses(CancellationToken cancellationToken)
    {
        var classDtos = await classService.GetClasses(cancellationToken);
        return Ok(classDtos);
    }
}