using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Moq;
using Schulmessenger.Api.Hubs;

namespace Schulmessenger.Tests.Common;

/// <summary>
/// Bündelt alle SignalR-Mocks für Controller-Tests, damit sie nicht in jeder Testklasse neu aufgesetzt werden müssen.
/// </summary>
public sealed class HubContextMockBundle
{
    public Mock<IHubContext<SchulmessengerHub>> HubContext { get; } = new();
    public Mock<IHubClients> Clients { get; } = new();
    public Mock<IClientProxy> GroupClientProxy { get; } = new();
    public Mock<IClientProxy> GroupExceptClientProxy { get; } = new();
    public Mock<IClientProxy> UserClientProxy { get; } = new();
    public Mock<IClientProxy> UsersClientProxy { get; } = new();
    public Mock<IGroupManager> Groups { get; } = new();

    public HubContextMockBundle()
    {
        Clients.Setup(c => c.Group(It.IsAny<string>())).Returns(GroupClientProxy.Object);
        Clients.Setup(c => c.GroupExcept(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()))
            .Returns(GroupExceptClientProxy.Object);
        Clients.Setup(c => c.User(It.IsAny<string>())).Returns(UserClientProxy.Object);
        Clients.Setup(c => c.Users(It.IsAny<IReadOnlyList<string>>())).Returns(UsersClientProxy.Object);

        HubContext.Setup(h => h.Clients).Returns(Clients.Object);
        HubContext.Setup(h => h.Groups).Returns(Groups.Object);
    }
}

/// <summary>
/// Hilfsmethoden zum Erzeugen von Benutzer-Claims und ControllerContext-Instanzen in Controller-Tests.
/// </summary>
public static class ControllerTestHelper
{
    /// <summary>
    /// Erstellt einen Test-ClaimsPrincipal mit typischen Benutzer-Claims.
    /// </summary>
    /// <param name="userId">Benutzer-ID für den NameIdentifier-Claim.</param>
    /// <param name="username">Anmeldename für den Name-Claim.</param>
    /// <param name="firstName">Vorname für den FirstName-Claim.</param>
    /// <param name="lastName">Nachname für den LastName-Claim.</param>
    /// <param name="role">Rollenname für den Role-Claim.</param>
    /// <returns>Fertiger ClaimsPrincipal mit TestAuth-Identität.</returns>
    public static ClaimsPrincipal CreateUserPrincipal(
        Guid userId,
        string username = "testuser",
        string firstName = "Max",
        string lastName = "Mustermann",
        string role = "Student")
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new("FirstName", firstName),
            new("LastName", lastName),
            new(ClaimTypes.Role, role)
        };

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    /// <summary>
    /// Erstellt einen ControllerContext mit optionalem Benutzer und X-Connection-Id-Header.
    /// </summary>
    /// <param name="user">Optionaler angemeldeter ClaimsPrincipal.</param>
    /// <param name="connectionId">Optionale SignalR-Connection-ID für den Request-Header.</param>
    /// <returns>Vorkonfigurierter ControllerContext für Controller-Tests.</returns>
    public static ControllerContext CreateControllerContext(
        ClaimsPrincipal? user = null,
        string? connectionId = null)
    {
        var httpContext = new DefaultHttpContext();
        if (user is not null)
        {
            httpContext.User = user;
        }

        if (connectionId is not null)
        {
            httpContext.Request.Headers["X-Connection-Id"] = connectionId;
        }

        return new ControllerContext { HttpContext = httpContext };
    }
}