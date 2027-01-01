using Schulmessenger.Application.Models;

namespace Schulmessenger.Application.Interfaces.Services;

/// <summary>
/// Schnittstelle zum Abruf aktiver Klassendaten aus der externen KlaTapp-API.
/// </summary>
public interface IKlaTappService
{
    /// <summary>
    /// Lädt die aktiven Klassennamen von KlaTapp und normiert sie auf Großbuchstaben.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der HTTP-Anfrage.</param>
    /// <returns>Liste der aktiven Klassen aus KlaTapp.</returns>
    Task<IReadOnlyCollection<KlaTappClassDto>> GetActiveClasses(CancellationToken cancellationToken = default);
}