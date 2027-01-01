using System.Security.Authentication;
using System.Security.Claims;
using Schulmessenger.Api.Extensions;

namespace Schulmessenger.Tests.Extensions;

/// <summary>
/// Unit-Tests für das sichere Auslesen der Benutzer-ID aus ClaimsPrincipal.
/// </summary>
public class ClaimsPrincipalExtensionTests
{
    [Fact]
    public void GetUserId_ValidClaim_ReturnsUserId()
    {
        // Arrange
        var expectedUserId = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, expectedUserId.ToString())],
            "TestAuth"));

        // Act
        var result = principal.GetUserId();

        // Assert
        Assert.Equal(expectedUserId, result);
    }

    [Fact]
    public void GetUserId_MissingClaim_ThrowsAuthenticationException()
    {
        // Arrange
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "max")],
            "TestAuth"));

        // Act
        Action act = () => principal.GetUserId();

        // Assert
        var exception = Assert.Throws<AuthenticationException>(act);
        Assert.Equal("Ungültiger UserId-Claim!", exception.Message);
    }

    [Fact]
    public void GetUserId_InvalidGuidFormat_ThrowsAuthenticationException()
    {
        // Arrange
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "keine-gueltige-guid")],
            "TestAuth"));

        // Act
        Action act = () => principal.GetUserId();

        // Assert
        var exception = Assert.Throws<AuthenticationException>(act);
        Assert.Equal("Ungültiger UserId-Claim!", exception.Message);
    }

    [Fact]
    public void GetUserId_EmptyGuidClaim_ThrowsAuthenticationException()
    {
        // Arrange
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.Empty.ToString())],
            "TestAuth"));

        // Act
        Action act = () => principal.GetUserId();

        // Assert
        var exception = Assert.Throws<AuthenticationException>(act);
        Assert.Equal("Ungültiger UserId-Claim!", exception.Message);
    }
}