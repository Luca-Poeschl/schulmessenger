using Schulmessenger.Application.Services.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Tests.Services.Auth;

/// <summary>
/// Unit-Tests für die Test-Lehrer-Sonderbehandlung und LDAP-Delegation im DevLdapService.
/// </summary>
[Collection("EnvironmentVariables")]
public class DevLdapServiceTests
{
    private const string TestEmployeeGuid = "00000000-0000-4000-8000-000000000001";
    private const string TestEmployeeUsername = "testemp";
    private const string TestEmployeePassword = "TestPassword123!";
    private const string AdminGuid = "00000000-0000-4000-8000-000000000099";
    private const string AdminUsername = "sysadmin";
    private const string AdminPassword = "AdminPassword123!";

    private static readonly string[] AllEnvVars =
    [
        "TEST_EMPLOYEE_GUID",
        "TEST_EMPLOYEE_USERNAME",
        "TEST_EMPLOYEE_PASSWORD",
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

    private static Dictionary<string, string?> SaveEnvVars() =>
        AllEnvVars.ToDictionary(name => name, Environment.GetEnvironmentVariable);

    private static void RestoreEnvVars(Dictionary<string, string?> originalValues)
    {
        foreach (var (name, value) in originalValues)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    private static void SetValidEnvVars(string ldapPort = "-1")
    {
        Environment.SetEnvironmentVariable("TEST_EMPLOYEE_GUID", TestEmployeeGuid);
        Environment.SetEnvironmentVariable("TEST_EMPLOYEE_USERNAME", TestEmployeeUsername);
        Environment.SetEnvironmentVariable("TEST_EMPLOYEE_PASSWORD", TestEmployeePassword);
        Environment.SetEnvironmentVariable("LDAP_HOST", "localhost");
        Environment.SetEnvironmentVariable("LDAP_PORT", ldapPort);
        Environment.SetEnvironmentVariable("LDAP_DOMAIN", "htl.local");
        Environment.SetEnvironmentVariable("LDAP_BASE_DN", "DC=htl,DC=local");
        Environment.SetEnvironmentVariable("LDAP_STUDENT_PATH", "OU=Schueler,DC=htl,DC=local");
        Environment.SetEnvironmentVariable("LDAP_EMPLOYEE_PATH", "OU=Lehrer,DC=htl,DC=local");
        Environment.SetEnvironmentVariable("ADMIN_GUID", AdminGuid);
        Environment.SetEnvironmentVariable("ADMIN_USERNAME", AdminUsername);
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD", AdminPassword);
    }

    [Theory]
    [InlineData("TEST_EMPLOYEE_GUID", "TEST_EMPLOYEE_GUID ist nicht gesetzt!")]
    [InlineData("TEST_EMPLOYEE_USERNAME", "TEST_EMPLOYEE_USERNAME ist nicht gesetzt!")]
    [InlineData("TEST_EMPLOYEE_PASSWORD", "TEST_EMPLOYEE_PASSWORD ist nicht gesetzt!")]
    public void Constructor_MissingTestEmployeeEnvVars_ThrowsInvalidOperationException(
        string missingVariable,
        string expectedMessage)
    {
        // Arrange
        var original = SaveEnvVars();
        try
        {
            SetValidEnvVars();
            Environment.SetEnvironmentVariable(missingVariable, null);

            // Act
            var act = () => new DevLdapService(null!);

            // Assert
            var ex = Assert.Throws<InvalidOperationException>(act);
            Assert.Equal(expectedMessage, ex.Message);
        }
        finally
        {
            RestoreEnvVars(original);
        }
    }

    [Fact]
    public void Authenticate_MatchingTestEmployeeCredentials_ReturnsTestEmployeeWithoutCallingInnerLdap()
    {
        // Arrange
        var original = SaveEnvVars();
        try
        {
            SetValidEnvVars();
            var service = new DevLdapService(null!);

            // Act
            var result = service.Authenticate(TestEmployeeUsername, TestEmployeePassword);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(Guid.Parse(TestEmployeeGuid), result.ObjektGuid);
            Assert.Equal("TestVorname", result.FirstName);
            Assert.Equal("TestNachname", result.LastName);
            Assert.Equal(UserRole.Employee, result.Role);
            Assert.Null(result.ClassName);
            Assert.Null(result.ErrorMessage);
        }
        finally
        {
            RestoreEnvVars(original);
        }
    }

    [Theory]
    [InlineData(TestEmployeeUsername, "wrong-password")]
    [InlineData("other-user", TestEmployeePassword)]
    [InlineData("normal.user", "secret")]
    public void Authenticate_NonMatchingCredentials_DelegatesToInnerLdapService(string username, string password)
    {
        // Arrange
        var original = SaveEnvVars();
        try
        {
            // Port -1 lässt LdapDirectoryIdentifier sofort in den Catch-Block von LdapService.Authenticate laufen
            SetValidEnvVars(ldapPort: "-1");
            var innerLdap = new LdapService();
            var service = new DevLdapService(innerLdap);

            // Act
            var result = service.Authenticate(username, password);

            // Assert
            Assert.False(result.Success);
            Assert.Null(result.Role);
            Assert.Equal("LDAP-Server nicht erreichbar!", result.ErrorMessage);
        }
        finally
        {
            RestoreEnvVars(original);
        }
    }

    [Fact]
    public void GetAllActiveObjectGuids_WhenCancelled_PropagatesOperationCanceledExceptionFromInnerLdapService()
    {
        // Arrange
        var original = SaveEnvVars();
        try
        {
            SetValidEnvVars(ldapPort: "389");
            var innerLdap = new LdapService();
            var service = new DevLdapService(innerLdap);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act
            var act = () => service.GetAllActiveObjectGuids(cts.Token);

            // Assert
            Assert.Throws<OperationCanceledException>(act);
        }
        finally
        {
            RestoreEnvVars(original);
        }
    }

    [Fact]
    public void Authenticate_MatchingAdminCredentials_DelegatesToInnerLdapAndReturnsAdministrator()
    {
        // Arrange
        var original = SaveEnvVars();
        try
        {
            SetValidEnvVars(ldapPort: "-1");
            var innerLdap = new LdapService();
            var service = new DevLdapService(innerLdap);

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
            RestoreEnvVars(original);
        }
    }
}