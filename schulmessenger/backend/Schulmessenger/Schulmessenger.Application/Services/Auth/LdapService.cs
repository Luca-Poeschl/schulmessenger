using System.DirectoryServices.Protocols;
using System.Net;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services.Auth;

/// <summary>
/// Kommuniziert mit dem Active Directory bzw. LDAP-Server zur Anmeldung und Benutzerabfrage.
/// </summary>
public class LdapService : ILdapService
{
    private readonly string _ldapHost = Environment.GetEnvironmentVariable("LDAP_HOST") ??
                                        throw new InvalidOperationException("LDAP_HOST ist nicht gesetzt!");

    private readonly int _ldapPort = int.Parse(Environment.GetEnvironmentVariable("LDAP_PORT") ??
                                               throw new InvalidOperationException("LDAP_PORT ist nicht gesetzt"));

    private readonly string _ldapDomain = Environment.GetEnvironmentVariable("LDAP_DOMAIN") ??
                                          throw new InvalidOperationException("LDAP_DOMAIN ist nicht gesetzt!");

    private readonly string _ldapBaseDn = Environment.GetEnvironmentVariable("LDAP_BASE_DN") ??
                                          throw new InvalidOperationException("LDAP_BASE_DN ist nicht gesetzt!");

    private readonly string _ldapStudentPath = Environment.GetEnvironmentVariable("LDAP_STUDENT_PATH") ??
                                               throw new InvalidOperationException(
                                                   "LDAP_STUDENT_PATH ist nicht gesetzt!");

    private readonly string _ldapEmployeePath = Environment.GetEnvironmentVariable("LDAP_EMPLOYEE_PATH") ??
                                                throw new InvalidOperationException(
                                                    "LDAP_EMPLOYEE_PATH ist nicht gesetzt!");
    
    private readonly string _adminGuid = Environment.GetEnvironmentVariable("ADMIN_GUID") ??
                                         throw new InvalidOperationException(
                                             "ADMIN_GUID ist nicht gesetzt!");

    private readonly string _adminUsername = Environment.GetEnvironmentVariable("ADMIN_USERNAME") ??
                                             throw new InvalidOperationException(
                                                 "ADMIN_USERNAME ist nicht gesetzt!");

    private readonly string _adminPassword = Environment.GetEnvironmentVariable("ADMIN_PASSWORD") ??
                                             throw new InvalidOperationException(
                                                 "ADMIN_PASSWORD ist nicht gesetzt!");

    /// <summary>
    /// Authentifiziert einen Benutzer gegen LDAP oder das hinterlegte Admin-Konto und liest Name, Rolle und Klasse aus.
    /// </summary>
    /// <param name="username">Anmeldename des Benutzers.</param>
    /// <param name="password">Passwort des Benutzers.</param>
    /// <returns>Ergebnis der Authentifizierung mit ObjectGUID, Name, Rolle und optionalem Klassennamen.</returns>
    public LdapUserResultDto Authenticate(string username, string password)
    {
        try
        {
            if (username == _adminUsername && password == _adminPassword)
            {
                return new LdapUserResultDto(true, Guid.Parse(_adminGuid), "System", "Admin",
                    UserRole.Administrator, null);
            }
            
            var serverId = new LdapDirectoryIdentifier(_ldapHost, _ldapPort);
            using var connection = new LdapConnection(serverId);
            connection.SessionOptions.ReferralChasing =
                ReferralChasingOptions.None; // Liefert standardmäßig Verweise auf andere Verzeichnisse mit
            connection.SessionOptions.ProtocolVersion = 3;
            connection.Timeout = TimeSpan.FromSeconds(3); // Damit der Thread nicht blockiert wird

            var credential = new NetworkCredential(username, password, _ldapDomain);
            connection.Credential = credential;
            connection.AuthType = AuthType.Basic;
            connection.Bind(credential);

            var searchFilter = $"(sAMAccountName={EscapeLdapFilterValue(username)})";
            var attributes = new[] { "distinguishedName", "cn", "objectGUID" };

            var searchRequest = new SearchRequest(_ldapBaseDn, searchFilter, SearchScope.Subtree, attributes);
            var response = (SearchResponse)connection.SendRequest(searchRequest);

            if (response.Entries.Count == 0)
                return new LdapUserResultDto(false, null, null, null, null, null);

            var entry = response.Entries[0];
            var dn = entry.DistinguishedName;

            var objectGuidAttribute = entry.Attributes["objectGUID"];
            if (objectGuidAttribute is null)
                return new LdapUserResultDto(false, null, null, null, null, null, "LDAP-ObjectGUID nicht vorhanden!");

            var values = objectGuidAttribute.GetValues(typeof(byte[]));
            if (values.Length == 0 || values[0] is not byte[] { Length: 16 } bytes)
                return new LdapUserResultDto(false, null, null, null, null, null,
                    "LDAP-ObjectGUID hat ein ungültiges Format!");

            var objectGuid = new Guid(bytes);

            var cn = entry.Attributes["cn"]?[0]?.ToString();
            string firstName;
            string lastName;

            if (!string.IsNullOrWhiteSpace(cn))
            {
                var nameParts = cn.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (nameParts.Length >= 2)
                {
                    lastName = nameParts[0];
                    firstName = string.Join(" ", nameParts.Skip(1));
                }
                else
                {
                    lastName = string.Empty;
                    firstName = nameParts[0];
                }
            }
            else
            {
                return new LdapUserResultDto(false, null, null, null, null, null, "CN wurde nicht gefunden!");
            }

            var (role, className) = ParseRoleAndClassName(dn);

            return role is null
                ? new LdapUserResultDto(false, null, null, null, null, null, "Benutzer hat keine Rolle!")
                : new LdapUserResultDto(true, objectGuid, firstName, lastName, role, className);
        }
        catch (LdapException le)
        {
            if (le.ErrorCode == 49)
                return new LdapUserResultDto(false, null, null, null, null, null, "Ungültige Anmeldedaten!");

            return new LdapUserResultDto(false, null, null, null, null, null, "LDAP-Server nicht erreichbar!");
        }
        catch (Exception)
        {
            return new LdapUserResultDto(false, null, null, null, null, null, "LDAP-Server nicht erreichbar!");
        }
    }

    /// <summary>
    /// Leitet aus dem Distinguished Name die Benutzerrolle und bei Schülern den Klassennamen ab.
    /// </summary>
    /// <param name="dn">Vollständiger Distinguished Name des LDAP-Eintrags.</param>
    /// <returns>Tupel aus erkannter Benutzerrolle und normiertem Klassennamen.</returns>
    private (UserRole? Role, string? ClassName) ParseRoleAndClassName(string dn)
    {
        if (dn.EndsWith(_ldapEmployeePath, StringComparison.OrdinalIgnoreCase))
            return (UserRole.Employee, null);

        if (dn.EndsWith(_ldapStudentPath, StringComparison.OrdinalIgnoreCase))
        {
            var parts = dn.Split(',').Select(p => p.Trim()).ToList();

            var classPart = parts.FirstOrDefault(p =>
                p.StartsWith("OU=", StringComparison.OrdinalIgnoreCase) &&
                !_ldapStudentPath.Contains(p, StringComparison.OrdinalIgnoreCase));

            var rawClassName = classPart?.Substring(3);
            var className = string.IsNullOrWhiteSpace(rawClassName) ? null : rawClassName.Trim().ToUpperInvariant();

            return (UserRole.Student, className);
        }

        return (null, null);
    }

    /// <summary>
    /// Escaped Sonderzeichen in Eingabewerten zum Schutz vor LDAP-Filter-Injection.
    /// </summary>
    /// <param name="value">Ungeprüfter Suchwert für den LDAP-Filter.</param>
    /// <returns>Für LDAP-Suchfilter sicher maskierte Zeichenkette.</returns>
    private static string EscapeLdapFilterValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value
            .Replace(@"\", @"\5c")
            .Replace("*", @"\2a")
            .Replace("(", @"\28")
            .Replace(")", @"\29")
            .Replace("\0", @"\00"); // NUL-Byte-Sperre
    }
    
    /// <summary>
    /// Ruft per Paging alle ObjectGUIDs aktiver Schüler- und Lehrer-Konten aus LDAP ab.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der paginierten LDAP-Suche.</param>
    /// <returns>Menge aller aktiven ObjectGUIDs aus den Schüler- und Mitarbeiter-OUs.</returns>
    public HashSet<Guid> GetAllActiveObjectGuids(CancellationToken cancellationToken = default)
    {
        var activeGuids = new HashSet<Guid>();
        var searchPaths = new[] { _ldapStudentPath, _ldapEmployeePath };

        // ObjectCategory = Person und ObjectClass = User und userAccountControl != AccountDisable
        const string filter = "(&(objectCategory=person)(objectClass=user)(!(userAccountControl:1.2.840.113556.1.4.803:=2)))";

        var serverId = new LdapDirectoryIdentifier(_ldapHost, _ldapPort);
        using var connection = new LdapConnection(serverId);

        foreach (var path in searchPaths)
        {
            var request = new SearchRequest(
                path,
                filter,
                SearchScope.Subtree,
                "objectGUID"
            );

            var pageRequest = new PageResultRequestControl(500);
            request.Controls.Add(pageRequest);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var response = (SearchResponse)connection.SendRequest(request);

                foreach (SearchResultEntry entry in response.Entries)
                {
                    var objectGuidAttribute = entry.Attributes["objectGUID"];
                    if (objectGuidAttribute is null) continue;

                    var values = objectGuidAttribute.GetValues(typeof(byte[]));
                    if (values.Length > 0 && values[0] is byte[] { Length: 16 } bytes)
                    {
                        activeGuids.Add(new Guid(bytes));
                    }
                }

                var pageResponse = response.Controls
                    .OfType<PageResultResponseControl>()
                    .FirstOrDefault();

                if (pageResponse is null || pageResponse.Cookie.Length == 0)
                    break;

                // Zustand, wo die Response aufgehört hat und die nächste Request fortsetzen soll (Anzahl der Einträge)
                pageRequest.Cookie = pageResponse.Cookie;
            }
        }
        return activeGuids;
    }
}