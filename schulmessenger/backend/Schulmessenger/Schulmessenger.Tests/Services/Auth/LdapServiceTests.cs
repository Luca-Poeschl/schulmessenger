using Schulmessenger.Application.Services.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Tests.Services.Auth;

/// <summary>
/// Unit-Tests für Admin-Bypass, DN-Rollenparsing und Filter-Escaping im LdapService.
/// </summary>
[Collection("EnvironmentVariables")]
public class LdapServiceTests
{
    private const string AdminGuid = "00000000-0000-4000-8000-000000000099";
    private const string AdminUsername = "sysadmin";
    private const string AdminPassword = "AdminPassword123!";

    private static readonly string[] LdapEnvVars =
    [
        "LDAP_HOST",
        "LDAP_PORT",
        "LDAP_DOMAIN",
        "LDAP_BASE_DN",
        "LDAP_STUDENT_PATH",
        "LDAP_EMPLOYEE_PATH",
        "ADMIN_GUID",
        "ADMIN_USERNAME",
        "ADMIN_PASSWORD"
    ];

    private static Dictionary<string, string?> SaveLdapEnvVars() =>
        LdapEnvVars.ToDictionary(name => name, Environment.GetEnvironmentVariable);

    private static void RestoreLdapEnvVars(Dictionary<string, string?> originalValues)
    {
        foreach (var (name, value) in originalValues)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    private static void SetValidLdapEnvVars(string port = "389")
    {
        Environment.SetEnvironmentVariable("LDAP_HOST", "localhost");
        Environment.SetEnvironmentVariable("LDAP_PORT", port);
        Environment.SetEnvironmentVariable("LDAP_DOMAIN", "htl.local");
        Environment.SetEnvironmentVariable("LDAP_BASE_DN", "DC=htl,DC=local");
        Environment.SetEnvironmentVariable("LDAP_STUDENT_PATH", "OU=Schueler,DC=htl,DC=local");
        Environment.SetEnvironmentVariable("LDAP_EMPLOYEE_PATH", "OU=Lehrer,DC=htl,DC=local");
        Environment.SetEnvironmentVariable("ADMIN_GUID", AdminGuid);
        Environment.SetEnvironmentVariable("ADMIN_USERNAME", AdminUsername);
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD", AdminPassword);
    }

    [Theory]
    [InlineData("LDAP_HOST", "LDAP_HOST ist nicht gesetzt!")]
    [InlineData("LDAP_PORT", "LDAP_PORT ist nicht gesetzt")]
    [InlineData("LDAP_DOMAIN", "LDAP_DOMAIN ist nicht gesetzt!")]
    [InlineData("LDAP_BASE_DN", "LDAP_BASE_DN ist nicht gesetzt!")]
    [InlineData("LDAP_STUDENT_PATH", "LDAP_STUDENT_PATH ist nicht gesetzt!")]
    [InlineData("LDAP_EMPLOYEE_PATH", "LDAP_EMPLOYEE_PATH ist nicht gesetzt!")]
    [InlineData("ADMIN_GUID", "ADMIN_GUID ist nicht gesetzt!")]
    [InlineData("ADMIN_USERNAME", "ADMIN_USERNAME ist nicht gesetzt!")]
    [InlineData("ADMIN_PASSWORD", "ADMIN_PASSWORD ist nicht gesetzt!")]
    public void Constructor_MissingRequiredEnvVar_ThrowsInvalidOperationException(
        string missingVariable,
        string expectedMessage)
    {
        // Arrange
        var originalValues = SaveLdapEnvVars();
        try
        {
            SetValidLdapEnvVars();
            Environment.SetEnvironmentVariable(missingVariable, null);

            // Act
            var act = () => new LdapService();

            // Assert
            var ex = Assert.Throws<InvalidOperationException>(act);
            Assert.Equal(expectedMessage, ex.Message);
        }
        finally
        {
            RestoreLdapEnvVars(originalValues);
        }
    }

    [Fact]
    public void Constructor_InvalidLdapPort_ThrowsFormatException()
    {
        // Arrange
        var originalValues = SaveLdapEnvVars();
        try
        {
            SetValidLdapEnvVars(port: "kein-port");

            // Act
            var act = () => new LdapService();

            // Assert
            Assert.Throws<FormatException>(act);
        }
        finally
        {
            RestoreLdapEnvVars(originalValues);
        }
    }

    [Fact]
    public void Authenticate_WhenLdapServerUnreachable_ReturnsFailureResult()
    {
        // Arrange
        var originalValues = SaveLdapEnvVars();
        try
        {
            SetValidLdapEnvVars(port: "-1");
            var service = new LdapService();

            // Act
            var result = service.Authenticate("max.muster", "geheim");

            // Assert
            Assert.False(result.Success);
            Assert.Null(result.ObjektGuid);
            Assert.Null(result.FirstName);
            Assert.Null(result.LastName);
            Assert.Null(result.Role);
            Assert.Null(result.ClassName);
            Assert.Equal("LDAP-Server nicht erreichbar!", result.ErrorMessage);
        }
        finally
        {
            RestoreLdapEnvVars(originalValues);
        }
    }

    [Fact]
    public void GetAllActiveObjectGuids_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        // Arrange
        var originalValues = SaveLdapEnvVars();
        try
        {
            SetValidLdapEnvVars(port: "389");
            var service = new LdapService();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act
            var act = () => service.GetAllActiveObjectGuids(cts.Token);

            // Assert
            Assert.Throws<OperationCanceledException>(act);
        }
        finally
        {
            RestoreLdapEnvVars(originalValues);
        }
    }

    [Fact]
    public void Authenticate_MatchingAdminCredentials_ReturnsAdministratorWithoutContactingLdap()
    {
        // Arrange
        var originalValues = SaveLdapEnvVars();
        try
        {
            // Port -1 würde bei LDAP-Zugriff sofort fehlschlagen -> beweist lokalen Admin-Check
            SetValidLdapEnvVars(port: "-1");
            var service = new LdapService();

            // Act
            var result = service.Authenticate(AdminUsername, AdminPassword);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(Guid.Parse(AdminGuid), result.ObjektGuid);
            Assert.Equal("System", result.FirstName);
            Assert.Equal("Admin", result.LastName);
            Assert.Equal(UserRole.Administrator, result.Role);
            Assert.Null(result.ClassName);
            Assert.Null(result.ErrorMessage);
        }
        finally
        {
            RestoreLdapEnvVars(originalValues);
        }
    }

    [Theory]
    [InlineData(AdminUsername, "wrong-password")]
    [InlineData("other-admin", AdminPassword)]
    public void Authenticate_WrongAdminCredentials_FallsBackToLdap(string username, string password)
    {
        // Arrange
        var originalValues = SaveLdapEnvVars();
        try
        {
            SetValidLdapEnvVars(port: "-1");
            var service = new LdapService();

            // Act
            var result = service.Authenticate(username, password);

            // Assert
            Assert.False(result.Success);
            Assert.Null(result.Role);
            Assert.Equal("LDAP-Server nicht erreichbar!", result.ErrorMessage);
        }
        finally
        {
            RestoreLdapEnvVars(originalValues);
        }
    }
}