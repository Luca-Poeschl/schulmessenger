using System.Net.Http.Json;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Ruft aktuelle Klassen-Stammdaten über die KlaTapp-Schnittstelle ab.
/// </summary>
public class KlaTappService(HttpClient httpClient) : IKlaTappService

{
    private readonly string _klaTappAddress = Environment.GetEnvironmentVariable("KLATAPP_ADDRESS") ??
                                                    throw new InvalidOperationException(
                                                        "KLATAPP_ADDRESS ist nicht gesetzt!");
    
    /// <summary>
    /// Lädt die aktiven Klassennamen von KlaTapp und normiert sie auf Großbuchstaben.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der HTTP-Anfrage.</param>
    /// <returns>Liste der aktiven Klassen aus KlaTapp.</returns>
    public async Task<IReadOnlyCollection<KlaTappClassDto>> GetActiveClasses(
        CancellationToken cancellationToken = default)
    {
        var response =
            await httpClient.GetFromJsonAsync<KlaTappBasedataDto>(_klaTappAddress,
                cancellationToken);

        return response?.Classes?.Select(c => c with { ClassName = c.ClassName.ToUpperInvariant() }).ToList() ?? [];
    }
}