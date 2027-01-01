using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models.Auth;

namespace Schulmessenger.Api.Controllers;

/// <summary>
/// Stellt Authentifizierungs-Endpunkte für Login, Token-Refresh und Logout über HttpOnly-Cookies bereit.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class AuthController(
    IAuthService authService,
    IWebHostEnvironment webHostEnvironment,
    IHubContext<SchulmessengerHub> schulmessengerHub) : ControllerBase
{
    /// <summary>
    /// Meldet einen Benutzer an, setzt die Auth-Cookies und sendet eventuelle Systemhinweise über SignalR.
    /// </summary>
    /// <param name="loginRequestDto">Anmeldedaten (Benutzername und Passwort).</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Login-Vorgangs.</param>
    /// <returns>HTTP 200 OK mit Profildaten des angemeldeten Benutzers oder HTTP 400 bei leeren Eingaben.</returns>
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequestDto loginRequestDto, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(loginRequestDto.Username) || string.IsNullOrWhiteSpace(loginRequestDto.Password))
            return Problem(statusCode: StatusCodes.Status400BadRequest,
                detail: "Benutzername und Passwort sind erforderlich!");

        var loginResult = await authService.Login(loginRequestDto, cancellationToken);

        foreach (var systemMessage in loginResult.SystemMessages)
        {
            await schulmessengerHub.Clients.Group(systemMessage.ChatId.ToString())
                .SendAsync("ReceiveMessage", systemMessage, cancellationToken);
        }

        SetTokenCookies(loginResult.LoginResponseDto.AccessToken, loginResult.LoginResponseDto.RefreshToken);

        return Ok(new
        {
            loginResult.LoginResponseDto.UserId, loginResult.LoginResponseDto.FirstName,
            loginResult.LoginResponseDto.LastName, loginResult.LoginResponseDto.Role,
            loginResult.LoginResponseDto.ClassName
        });
    }

    /// <summary>
    /// Erneuert abgelaufene Access-Tokens anhand des Refresh-Token-Cookies.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent bei Erfolg oder HTTP 401 bei fehlendem bzw. ungültigem Refresh-Token.</returns>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue("refreshToken", out var refreshToken) ||
            string.IsNullOrWhiteSpace(refreshToken))
            return Problem(statusCode: StatusCodes.Status401Unauthorized,
                detail: "Kein RefreshToken im Cookie gefunden!");


        var result = await authService.RefreshTokens(refreshToken, cancellationToken);
        if (result is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized,
                detail: "Ungültiger RefreshToken!");

        SetTokenCookies(result.AccessToken, result.RefreshToken);

        return NoContent();
    }

    /// <summary>
    /// Widerruft das aktuelle Refresh-Token und löscht die Session-Cookies im Browser.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>HTTP 204 NoContent nach Entfernung der Cookies.</returns>
    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke(CancellationToken cancellationToken)
    {
        if (Request.Cookies.TryGetValue("refreshToken", out var refreshToken) &&
            !string.IsNullOrWhiteSpace(refreshToken))
            await authService.RevokeToken(refreshToken, cancellationToken);

        DeleteTokenCookies();

        return NoContent();
    }

    /// <summary>
    /// Speichert Access- und Refresh-Token als HttpOnly-Cookies in der Antwort.
    /// </summary>
    /// <param name="accessToken">Signiertes JWT-Access-Token.</param>
    /// <param name="refreshToken">Neues Refresh-Token.</param>
    private void SetTokenCookies(string accessToken, string refreshToken)
    {
        var accessCookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = !webHostEnvironment.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddMinutes(15),
            Path = "/"
        };

        var refreshCookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = !webHostEnvironment.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
            Path = "/"
        };

        Response.Cookies.Append("jwt", accessToken, accessCookieOptions);
        Response.Cookies.Append("refreshToken", refreshToken, refreshCookieOptions);
    }

    /// <summary>
    /// Entfernt Access- und Refresh-Token-Cookies beim Abmelden.
    /// </summary>
    private void DeleteTokenCookies()
    {
        Response.Cookies.Delete("jwt", new CookieOptions
        {
            HttpOnly = true,
            Secure = !webHostEnvironment.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
        Response.Cookies.Delete("refreshToken", new CookieOptions
        {
            HttpOnly = true,
            Secure = !webHostEnvironment.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
    }
}