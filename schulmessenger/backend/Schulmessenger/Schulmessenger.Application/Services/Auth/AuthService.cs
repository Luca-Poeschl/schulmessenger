using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Interfaces.Services.Auth;
using Schulmessenger.Application.Models;
using Schulmessenger.Application.Models.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services.Auth;

/// <summary>
/// Steuert Anmeldung, Token-Erneuerung und Abmeldung inklusive LDAP- und Klassensynchronisation.
/// </summary>
public class AuthService(
    ILdapService ldapService,
    ITokenService tokenService,
    ISchulmessengerDbContext db,
    IClassGroupSyncService classGroupSyncService,
    IMessageService messageService)
    : IAuthService
{
    /// <summary>
    /// Authentifiziert einen Benutzer über LDAP, legt ihn bei Bedarf an oder aktualisiert ihn und erzeugt Access- sowie Refresh-Token.
    /// </summary>
    /// <param name="loginRequestDto">Eingegebene Anmeldedaten (Benutzername und Passwort).</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Anmeldevorgangs.</param>
    /// <returns>Login-Antwort mit Tokens und Benutzerdaten sowie erzeugten Systemnachrichten.</returns>
    /// <exception cref="UnauthorizedAccessException">LDAP-Anmeldung ist fehlgeschlagen oder ungültige Rolle/GUID.</exception>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern des Benutzers oder der Systemnachrichten.</exception>
    public async Task<LoginResultDto> Login(LoginRequestDto loginRequestDto,
        CancellationToken cancellationToken = default)
    {
        LdapUserResultDto ldapResult = ldapService.Authenticate(loginRequestDto.Username, loginRequestDto.Password);

        if (!ldapResult.Success || ldapResult.Role is null || ldapResult.ObjektGuid is null || ldapResult.ObjektGuid == Guid.Empty)
            throw new UnauthorizedAccessException(ldapResult.ErrorMessage ?? "Anmeldung fehlgeschlagen!");

        var user = await db.User
            .Include(u => u.Student)
            .ThenInclude(s => s!.Class)
            .Include(u => u.Employee)
            .FirstOrDefaultAsync(u =>
                u.UserId == ldapResult.ObjektGuid.Value, cancellationToken);

        var isNewUser = user is null;

        if (user is null)
        {
            user = new User()
            {
                UserId = (Guid)ldapResult.ObjektGuid,
                Username = loginRequestDto.Username,
                FirstName = ldapResult.FirstName!,
                LastName = ldapResult.LastName!,
                Role = ldapResult.Role.Value,
                CreatedAt = DateTimeOffset.UtcNow,
                LastLoginAt = DateTimeOffset.UtcNow
            };

            if (ldapResult.Role == UserRole.Employee)
            {
                user.Employee = new Employee() { UserId = user.UserId };
            }
            else if (ldapResult.Role == UserRole.Student)
            {
                user.Student = new Student()
                {
                    UserId = user.UserId,
                };
            }

            db.User.Add(user);
        }
        else
        {
            user.Username = loginRequestDto.Username;
            user.FirstName = ldapResult.FirstName ?? user.FirstName;
            user.LastName = ldapResult.LastName ?? user.LastName;
            user.LastLoginAt = DateTimeOffset.UtcNow;
            user.Role = ldapResult.Role.Value;

            if (user.Role == UserRole.Student)
            {
                if (user.Student is null)
                {
                    user.Student = new Student() { UserId = user.UserId };
                    db.Student.Add(user.Student);
                }

                if (user.Employee is not null)
                {
                    db.Employee.Remove(user.Employee);
                    user.Employee = null;
                }
            }
            else if (user.Role == UserRole.Employee)
            {
                if (user.Employee is null)
                {
                    user.Employee = new Employee() { UserId = user.UserId };
                    db.Employee.Add(user.Employee);
                }

                if (user.Student is not null)
                {
                    db.Student.Remove(user.Student);
                    user.Student = null;
                }
            }
        }

        var pendingSystemMessages =
            await classGroupSyncService.SyncClassAndClassGroup(user, ldapResult.ClassName, isNewUser,
                cancellationToken);

        var accessToken = tokenService.GenerateAccessToken(user);
        var refreshToken = tokenService.GenerateRefreshToken();

        var refreshTokenObject = new RefreshToken()
        {
            Token = refreshToken,
            UserId = user.UserId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
        };

        db.RefreshToken.Add(refreshTokenObject);

        var createdSystemMessages = new List<MessageDto>();
        if (pendingSystemMessages.Count == 0)
        {
            var changedLines = await db.SaveChangesAsync(cancellationToken);
            if (changedLines == 0)
                throw new Exception("Unerwarteter Fehler beim Speichern des Users!");
        }
        else
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                await db.SaveChangesAsync(cancellationToken);

                foreach (var pendingSystemMessage in pendingSystemMessages)
                {
                    var messageDto = await messageService.CreateSystemMessage(pendingSystemMessage.ChatId,
                        pendingSystemMessage.Content, cancellationToken);
                    createdSystemMessages.Add(messageDto);
                }

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        var response = new LoginResponseDto(accessToken, refreshToken, user.UserId, user.FirstName, user.LastName,
            user.Role,
            user.Student?.Class?.ClassName);

        return new LoginResultDto(response, createdSystemMessages);
    }

    /// <summary>
    /// Prüft ein Refresh-Token, rotiert es durch ein neues Token-Paar und gibt beide Tokens zurück.
    /// </summary>
    /// <param name="refreshToken">Bisheriges Refresh-Token aus dem Cookie.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Token-Erneuerung.</param>
    /// <returns>Neues Access- und Refresh-Token oder null bei ungültigem bzw. abgelaufenem Token.</returns>
    /// <exception cref="Exception">Unerwarteter Fehler beim Speichern der rotierten Tokens.</exception>
    public async Task<TokenResultDto?> RefreshTokens(string refreshToken, CancellationToken cancellationToken = default)
    {
        var existingToken = await db.RefreshToken
            .Include(r => r.User)
            .ThenInclude(u => u.Student)
            .ThenInclude(s => s!.Class)
            .FirstOrDefaultAsync(r => r.Token == refreshToken, cancellationToken);

        if (existingToken is null || existingToken.ExpiresAt <= DateTime.UtcNow)
            return null;

        db.RefreshToken.Remove(existingToken);

        var newAccessToken = tokenService.GenerateAccessToken(existingToken.User);
        var newRefreshToken = tokenService.GenerateRefreshToken();

        db.RefreshToken.Add(
            new RefreshToken()
            {
                Token = newRefreshToken,
                UserId = existingToken.UserId,
                ExpiresAt = DateTime.UtcNow.AddDays(7)
            });

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Refreshen der Tokens!");

        return new TokenResultDto(newAccessToken, newRefreshToken);
    }

    /// <summary>
    /// Widerruft ein gespeichertes Refresh-Token durch Löschen aus der Datenbank.
    /// </summary>
    /// <param name="refreshToken">Zu widerrufendes Refresh-Token.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Vorgangs.</param>
    /// <returns>True, wenn das Token gefunden und entfernt wurde, sonst false.</returns>
    /// <exception cref="Exception">Unerwarteter Fehler beim Entfernen des Refresh-Tokens.</exception>
    public async Task<bool> RevokeToken(string refreshToken, CancellationToken cancellationToken = default)
    {
        var existingToken = await db.RefreshToken
            .FirstOrDefaultAsync(r => r.Token == refreshToken, cancellationToken);

        if (existingToken is null)
            return false;

        db.RefreshToken.Remove(existingToken);

        var changedLines = await db.SaveChangesAsync(cancellationToken);
        if (changedLines == 0)
            throw new Exception("Unerwarteter Fehler beim Löschen des Tokens!");

        return true;
    }
}