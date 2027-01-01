using Schulmessenger.Application.Models.Auth;

namespace Schulmessenger.Application.Interfaces.Services.Auth;

/// <summary>
/// Schnittstelle für LDAP-Authentifizierung und Abruf aktiver Verzeichnisbenutzer.
/// </summary>
public interface ILdapService
{
    /// <summary>
    /// Authentifiziert einen Benutzer gegen LDAP und liest Name, Rolle und Klasse aus.
    /// </summary>
    /// <param name="username">Anmeldename des Benutzers.</param>
    /// <param name="password">Passwort des Benutzers.</param>
    /// <returns>Ergebnis der Authentifizierung inklusive Benutzerdaten und Rolle.</returns>
    LdapUserResultDto Authenticate(string username, string password);

    /// <summary>
    /// Ruft alle ObjectGUIDs aktiver Schüler- und Lehrer-Konten aus dem Verzeichnis ab.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Verzeichnisabfrage.</param>
    /// <returns>Menge aller aktiven Benutzer-GUIDs.</returns>
    HashSet<Guid> GetAllActiveObjectGuids(CancellationToken cancellationToken = default);
}