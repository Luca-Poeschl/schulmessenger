using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services.Auth;

/// <summary>
/// Erzeugt JWT-Access-Tokens und zufällige Refresh-Tokens für angemeldete Benutzer.
/// </summary>
public class TokenService : ITokenService
{
    private readonly string _secret = Environment.GetEnvironmentVariable("JWT_SECRET") ??
                                      throw new InvalidOperationException("JWT_SECRET ist nicht gesetzt!");

    /// <summary>
    /// Erstellt ein signiertes JWT-Access-Token mit Benutzer-ID, Name, Rolle und optionaler Klasse.
    /// </summary>
    /// <param name="user">Benutzerentität, für die das Token ausgestellt wird.</param>
    /// <returns>Signierter JWT-String mit 15 Minuten Gültigkeit.</returns>
    public string GenerateAccessToken(User user)
    {
        var handler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(_secret);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("FirstName", user.FirstName),
            new("LastName", user.LastName),
            new(ClaimTypes.Role, user.Role.ToString())
        };

        if (!string.IsNullOrWhiteSpace(user.Student?.Class?.ClassName))
        {
            claims.Add(new Claim("ClassName", user.Student.Class.ClassName ?? string.Empty));
        }

        var tokenDescriptor = new SecurityTokenDescriptor()
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(15),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256Signature
            )
        };

        var token = handler.CreateToken(tokenDescriptor);
        return handler.WriteToken(token);
    }

    /// <summary>
    /// Erzeugt ein kryptografisch zufälliges Refresh-Token als Base64-Zeichenkette.
    /// </summary>
    /// <returns>Base64-codierter Zufallsschlüssel mit 64 Bytes Entropie.</returns>
    public string GenerateRefreshToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }
}