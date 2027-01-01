using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Stellt Lesezugriffe auf die vorhandenen Schulklassen bereit.
/// </summary>
public class ClassService(ISchulmessengerDbContext db) : IClassService
{
    /// <summary>
    /// Gibt alle Klassen sortiert nach BFS-Klassen und Klassennamen zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbankabfrage.</param>
    /// <returns>Sortierte Liste aller gespeicherten Schulklassen.</returns>
    public async Task<IReadOnlyCollection<ClassDto>> GetClasses(CancellationToken cancellationToken = default)
    {
        var classes = await db.Class
            .AsNoTracking()
            .OrderByDescending(c => c.ClassName.StartsWith("BFS") ? 1 : 0)
            .ThenByDescending(c => c.ClassName)
            .Select(c => new ClassDto(c.ClassId, c.ClassName))
            .ToListAsync(cancellationToken);
        
        return classes;
    }
}