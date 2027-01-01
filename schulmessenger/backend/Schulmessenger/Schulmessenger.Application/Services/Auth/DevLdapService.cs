using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services.Auth;

/// <summary>
/// Entwicklungs-Wrapper um den LDAP-Service mit einem lokalen Test-Lehrer-Konto aus den Umgebungsvariablen.
/// </summary>
public class DevLdapService(LdapService innerLdapService) : ILdapService
{
    private readonly string _testEmployeeGuid = Environment.GetEnvironmentVariable("TEST_EMPLOYEE_GUID") ??
                                                throw new InvalidOperationException(
                                                    "TEST_EMPLOYEE_GUID ist nicht gesetzt!");

    private readonly string _testEmployeeUsername = Environment.GetEnvironmentVariable("TEST_EMPLOYEE_USERNAME") ??
                                                    throw new InvalidOperationException(
                                                        "TEST_EMPLOYEE_USERNAME ist nicht gesetzt!");

    private readonly string _testEmployeePassword = Environment.GetEnvironmentVariable("TEST_EMPLOYEE_PASSWORD") ??
                                                    throw new InvalidOperationException(
                                                        "TEST_EMPLOYEE_PASSWORD ist nicht gesetzt!");

    /// <summary>
    /// Prüft zuerst den konfigurierten Test-Lehrer-Login und delegiert andere Anmeldungen an den echten LDAP-Service.
    /// </summary>
    /// <param name="username">Eingegebener Benutzername.</param>
    /// <param name="password">Eingegebenes Passwort.</param>
    /// <returns>Ergebnis der Authentifizierung inklusive Benutzerdaten und Rolle.</returns>
    public LdapUserResultDto Authenticate(string username, string password)
    {
        if (username == _testEmployeeUsername && password == _testEmployeePassword)
        {
            return new LdapUserResultDto(true, Guid.Parse(_testEmployeeGuid), "TestVorname",
                "TestNachname", UserRole.Employee, null);
        }

        return innerLdapService.Authenticate(username, password);
    }

    /// <summary>
    /// Ergänzt die aktiven LDAP-GUIDs im Entwicklungsmodus um die GUID des Test-Lehrers.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der LDAP-Abfrage.</param>
    /// <returns>Menge aller aktiven ObjectGUIDs inklusive Test-Lehrer bei erreichbarem LDAP.</returns>
    public HashSet<Guid> GetAllActiveObjectGuids(CancellationToken cancellationToken = default)
    {
        var activeGuids = innerLdapService.GetAllActiveObjectGuids(cancellationToken);
        if (activeGuids.Count > 0) activeGuids.Add(new Guid(_testEmployeeGuid));

        return activeGuids;
    }
}