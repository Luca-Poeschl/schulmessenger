using Schulmessenger.Application.Models;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle zum Abrufen gespeicherter Schulklassen.
/// </summary>
public interface IClassService
{
    /// <summary>
    /// Gibt alle Klassen sortiert nach BFS-Klassen und Klassennamen zurück.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbankabfrage.</param>
    /// <returns>Sortierte Liste aller gespeicherten Schulklassen.</returns>
    public Task<IReadOnlyCollection<ClassDto>> GetClasses(CancellationToken cancellationToken = default);
}