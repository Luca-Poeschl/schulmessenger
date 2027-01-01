using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Moq;
using Schulmessenger.Api.Controllers;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models;
using Schulmessenger.Application.Models.Auth;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Controllers;

/// <summary>
/// Unit-Tests für Login, Token-Refresh, Revoke und Cookie-Verwaltung im AuthController.
/// </summary>
public class AuthControllerTests
{
    private readonly Mock<IAuthService> _authServiceMock = new();
    private readonly HubContextMockBundle _hubMock = new();

    [Theory]
    [InlineData("", "password")]
    [InlineData("   ", "password")]
    [InlineData(null, "password")]
    [InlineData("username", "")]
    [InlineData("username", "   ")]
    [InlineData("username", null)]
    public async Task Login_EmptyOrWhitespaceCredentials_Returns400ProblemDetails(
        string? username,
        string? password)
    {
        // Arrange
        var controller = CreateController(Environments.Development);
        var request = new LoginRequestDto(username!, password!);

        // Act
        var result = await controller.Login(request, CancellationToken.None);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);

        var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal("Benutzername und Passwort sind erforderlich!", problem.Detail);

        _authServiceMock.Verify(
            s => s.Login(It.IsAny<LoginRequestDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Empty(controller.Response.Headers.SetCookie.ToArray());
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public async Task Login_ValidCredentials_SetsCookiesAndReturnsOk(
        string environmentName,
        bool expectedSecureCookie)
    {
        // Arrange
        var controller = CreateController(environmentName);
        var request = new LoginRequestDto("max.mustermann", "secret");
        var userId = Guid.NewGuid();
        var loginResponse = new LoginResponseDto(
            "access-token-123",
            "refresh-token-456",
            userId,
            "Max",
            "Mustermann",
            UserRole.Student,
            "5AHIT");

        using var cts = new CancellationTokenSource();
        _authServiceMock
            .Setup(s => s.Login(request, cts.Token))
            .ReturnsAsync(new LoginResultDto(loginResponse, []));

        // Act
        var result = await controller.Login(request, cts.Token);

        // Assert
        _authServiceMock.Verify(s => s.Login(request, cts.Token), Times.Once);
        _hubMock.Clients.Verify(c => c.Group(It.IsAny<string>()), Times.Never);

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.NotNull(okResult.Value);

        var json = JsonSerializer.Serialize(okResult.Value);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(userId, root.GetProperty("UserId").GetGuid());
        Assert.Equal("Max", root.GetProperty("FirstName").GetString());
        Assert.Equal("Mustermann", root.GetProperty("LastName").GetString());
        Assert.Equal((int)UserRole.Student, root.GetProperty("Role").GetInt32());
        Assert.Equal("5AHIT", root.GetProperty("ClassName").GetString());
        Assert.False(root.TryGetProperty("AccessToken", out _));
        Assert.False(root.TryGetProperty("RefreshToken", out _));

        AssertTokenCookiesSet(controller, "access-token-123", "refresh-token-456", expectedSecureCookie);
    }

    [Fact]
    public async Task Login_WithSystemMessages_BroadcastsEachSystemMessageToChatGroup()
    {
        // Arrange
        var controller = CreateController(Environments.Development);
        var request = new LoginRequestDto("max.mustermann", "secret");
        var userId = Guid.NewGuid();
        var chatId1 = Guid.NewGuid();
        var chatId2 = Guid.NewGuid();
        var sysMsg1 = new MessageDto(chatId1, Guid.NewGuid(), "Klassengruppe erstellt.", null, "System", DateTimeOffset.UtcNow, true, false, []);
        var sysMsg2 = new MessageDto(chatId2, Guid.NewGuid(), "Max Mustermann wurde hinzugefügt.", null, "System", DateTimeOffset.UtcNow, true, false, []);

        var loginResponse = new LoginResponseDto(
            "access-token-123",
            "refresh-token-456",
            userId,
            "Max",
            "Mustermann",
            UserRole.Student,
            "5AHIT");

        using var cts = new CancellationTokenSource();
        _authServiceMock
            .Setup(s => s.Login(request, cts.Token))
            .ReturnsAsync(new LoginResultDto(loginResponse, [sysMsg1, sysMsg2]));

        // Act
        var result = await controller.Login(request, cts.Token);

        // Assert
        Assert.IsType<OkObjectResult>(result);
        _hubMock.Clients.Verify(c => c.Group(chatId1.ToString()), Times.Once);
        _hubMock.Clients.Verify(c => c.Group(chatId2.ToString()), Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], sysMsg1)),
                cts.Token),
            Times.Once);
        _hubMock.GroupClientProxy.Verify(
            p => p.SendCoreAsync(
                "ReceiveMessage",
                It.Is<object?[]>(args => args.Length == 1 && Equals(args[0], sysMsg2)),
                cts.Token),
            Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("refreshToken=")]
    [InlineData("refreshToken=%20%20%20")]
    public async Task Refresh_MissingOrEmptyCookie_Returns401ProblemDetails(string? cookieHeader)
    {
        // Arrange
        var controller = CreateController(Environments.Development);
        if (cookieHeader is not null)
        {
            controller.Request.Headers.Cookie = cookieHeader;
        }

        // Act
        var result = await controller.Refresh(CancellationToken.None);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, objectResult.StatusCode);

        var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.Status);
        Assert.Equal("Kein RefreshToken im Cookie gefunden!", problem.Detail);

        _authServiceMock.Verify(
            s => s.RefreshTokens(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Empty(controller.Response.Headers.SetCookie.ToArray());
    }

    [Fact]
    public async Task Refresh_InvalidToken_Returns401ProblemDetails()
    {
        // Arrange
        var controller = CreateController(Environments.Development);
        controller.Request.Headers.Cookie = "refreshToken=invalid-token";

        using var cts = new CancellationTokenSource();
        _authServiceMock
            .Setup(s => s.RefreshTokens("invalid-token", cts.Token))
            .ReturnsAsync((TokenResultDto?)null);

        // Act
        var result = await controller.Refresh(cts.Token);

        // Assert
        _authServiceMock.Verify(s => s.RefreshTokens("invalid-token", cts.Token), Times.Once);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, objectResult.StatusCode);

        var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.Status);
        Assert.Equal("Ungültiger RefreshToken!", problem.Detail);
        Assert.Empty(controller.Response.Headers.SetCookie.ToArray());
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public async Task Refresh_ValidToken_SetsNewCookiesAndReturnsNoContent(
        string environmentName,
        bool expectedSecureCookie)
    {
        // Arrange
        var controller = CreateController(environmentName);
        controller.Request.Headers.Cookie = "refreshToken=old-refresh-token";
        var tokenResult = new TokenResultDto("new-access-token", "new-refresh-token");

        using var cts = new CancellationTokenSource();
        _authServiceMock
            .Setup(s => s.RefreshTokens("old-refresh-token", cts.Token))
            .ReturnsAsync(tokenResult);

        // Act
        var result = await controller.Refresh(cts.Token);

        // Assert
        _authServiceMock.Verify(s => s.RefreshTokens("old-refresh-token", cts.Token), Times.Once);

        var noContent = Assert.IsType<NoContentResult>(result);
        Assert.Equal(StatusCodes.Status204NoContent, noContent.StatusCode);

        AssertTokenCookiesSet(controller, "new-access-token", "new-refresh-token", expectedSecureCookie);
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public async Task Revoke_WithRefreshTokenCookie_CallsServiceDeletesCookiesAndReturnsNoContent(
        string environmentName,
        bool expectedSecureCookie)
    {
        // Arrange
        var controller = CreateController(environmentName);
        controller.Request.Headers.Cookie = "refreshToken=active-refresh-token";

        using var cts = new CancellationTokenSource();
        _authServiceMock
            .Setup(s => s.RevokeToken("active-refresh-token", cts.Token))
            .ReturnsAsync(true);

        // Act
        var result = await controller.Revoke(cts.Token);

        // Assert
        _authServiceMock.Verify(s => s.RevokeToken("active-refresh-token", cts.Token), Times.Once);

        var noContent = Assert.IsType<NoContentResult>(result);
        Assert.Equal(StatusCodes.Status204NoContent, noContent.StatusCode);
        AssertTokenCookiesDeleted(controller, expectedSecureCookie);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("refreshToken=")]
    [InlineData("refreshToken=%20%20")]
    public async Task Revoke_WithoutRefreshTokenCookie_DeletesCookiesAndReturnsNoContent(string? cookieHeader)
    {
        // Arrange
        var controller = CreateController(Environments.Development);
        if (cookieHeader is not null)
        {
            controller.Request.Headers.Cookie = cookieHeader;
        }

        // Act
        var result = await controller.Revoke(CancellationToken.None);

        // Assert
        _authServiceMock.Verify(
            s => s.RevokeToken(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);

        var noContent = Assert.IsType<NoContentResult>(result);
        Assert.Equal(StatusCodes.Status204NoContent, noContent.StatusCode);
        AssertTokenCookiesDeleted(controller, expectedSecure: false);
    }

    private AuthController CreateController(string environmentName)
    {
        var webHostEnvironmentMock = new Mock<IWebHostEnvironment>();
        webHostEnvironmentMock.SetupGet(e => e.EnvironmentName).Returns(environmentName);

        return new AuthController(_authServiceMock.Object, webHostEnvironmentMock.Object, _hubMock.HubContext.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    private static void AssertTokenCookiesSet(
        AuthController controller,
        string expectedAccessToken,
        string expectedRefreshToken,
        bool expectedSecure)
    {
        var cookies = controller.Response.Headers.SetCookie.ToArray();
        Assert.Equal(2, cookies.Length);

        Assert.Contains(cookies, h =>
            h is not null &&
            h.Contains($"jwt={expectedAccessToken}") &&
            h.Contains("httponly") &&
            h.Contains("samesite=lax") &&
            h.Contains("path=/") &&
            h.Contains("; secure") == expectedSecure);

        Assert.Contains(cookies, h =>
            h is not null &&
            h.Contains($"refreshToken={expectedRefreshToken}") &&
            h.Contains("httponly") &&
            h.Contains("samesite=lax") &&
            h.Contains("path=/") &&
            h.Contains("; secure") == expectedSecure);
    }

    private static void AssertTokenCookiesDeleted(AuthController controller, bool expectedSecure)
    {
        var cookies = controller.Response.Headers.SetCookie.ToArray();
        Assert.Equal(2, cookies.Length);

        Assert.Contains(cookies, h =>
            h is not null &&
            h.StartsWith("jwt=;") &&
            h.Contains("expires=Thu, 01 Jan 1970") &&
            h.Contains("; secure") == expectedSecure);

        Assert.Contains(cookies, h =>
            h is not null &&
            h.StartsWith("refreshToken=;") &&
            h.Contains("expires=Thu, 01 Jan 1970") &&
            h.Contains("; secure") == expectedSecure);
    }
}