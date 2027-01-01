using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Interfaces.Services.Auth;

/// <summary>
/// Schnittstelle zum Erzeugen von JWT-Access-Tokens und Refresh-Tokens.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Erstellt ein signiertes JWT-Access-Token für den angegebenen Benutzer.
    /// </summary>
    /// <param name="user">Benutzerentität, für die das Token ausgestellt wird.</param>
    /// <returns>Signierter JWT-String mit 15 Minuten Gültigkeit.</returns>
    string GenerateAccessToken(User user);

    /// <summary>
    /// Erzeugt ein kryptografisch zufälliges Refresh-Token als Base64-Zeichenkette.
    /// </summary>
    /// <returns>Base64-codierter Zufallsschlüssel mit 64 Bytes Entropie.</returns>
    string GenerateRefreshToken();
}