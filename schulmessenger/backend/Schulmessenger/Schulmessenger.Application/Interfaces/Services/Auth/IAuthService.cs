using Schulmessenger.Application.Models.Auth;

namespace Schulmessenger.Application.Interfaces.Services.Auth;

/// <summary>
/// Schnittstelle für Anmeldung, Token-Erneuerung und Token-Widerruf.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Authentifiziert einen Benutzer über LDAP, legt ihn bei Bedarf an oder aktualisiert ihn und erzeugt Access- sowie Refresh-Token.
    /// </summary>
    /// <param name="loginRequestDto">Eingegebene Anmeldedaten (Benutzername und Passwort).</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Anmeldevorgangs.</param>
    /// <returns>Login-Antwort mit Tokens und Benutzerdaten sowie erzeugten Systemnachrichten.</returns>
    /// <exception cref="UnauthorizedAccessException">LDAP-Anmeldung ist fehlgeschlagen.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern des Benutzers oder der Systemnachrichten.</exception>
    Task<LoginResultDto> Login(LoginRequestDto loginRequestDto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Prüft ein Refresh-Token, rotiert es durch ein neues Token-Paar und gibt beide Tokens zurück.
    /// </summary>
    /// <param name="refreshToken">Bisheriges Refresh-Token aus dem Cookie.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Token-Erneuerung.</param>
    /// <returns>Neues Access- und Refresh-Token oder null bei ungültigem bzw. abgelaufenem Token.</returns>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der rotierten Tokens.</exception>
    Task<TokenResultDto?> RefreshTokens(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Widerruft ein gespeichertes Refresh-Token durch Löschen aus der Datenbank.
    /// </summary>
    /// <param name="refreshToken">Zu widerrufendes Refresh-Token.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>True, wenn das Token gefunden und entfernt wurde, sonst false.</returns>
    /// <exception cref="Exception">Unerwarteter Fehler beim Entfernen des Refresh-Tokens.</exception>
    Task<bool> RevokeToken(string refreshToken, CancellationToken cancellationToken = default);
}