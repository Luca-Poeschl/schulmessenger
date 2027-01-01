using System.Security.Authentication;
using System.Security.Claims;

namespace Schulmessenger.Api.Extensions;

/// <summary>
/// Erweiterungsmethoden zum Auslesen von Benutzer-Claims aus dem Security-Kontext.
/// </summary>
public static class ClaimsPrincipalExtension
{
    /// <summary>
    /// Liest die Benutzer-ID aus dem NameIdentifier-Claim oder wirft bei ungültigem Wert eine AuthenticationException.
    /// </summary>
    /// <param name="user">Authentifizierter ClaimsPrincipal der HTTP- oder SignalR-Anfrage.</param>
    /// <returns>Gültige GUID des angemeldeten Benutzers.</returns>
    /// <exception cref="AuthenticationException">NameIdentifier-Claim fehlt, ist keine gültige GUID oder leer.</exception>
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var claimValue = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claimValue, out var userId) || userId == Guid.Empty)
            throw new AuthenticationException("Ungültiger UserId-Claim!");

        return userId;
    }
}