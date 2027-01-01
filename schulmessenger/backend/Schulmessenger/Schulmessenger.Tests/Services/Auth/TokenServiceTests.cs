using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Schulmessenger.Application.Services.Auth;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Tests.Services.Auth;

/// <summary>
/// Unit-Tests für JWT-Claims, Laufzeit und Refresh-Token-Erzeugung im TokenService.
/// </summary>
[Collection("EnvironmentVariables")]
public class TokenServiceTests
{
    private const string ValidJwtSecret = "super-secret-jwt-key-for-unit-tests-at-least-32-bytes!";

    private static ClaimsPrincipal ValidateJwt(string tokenString, string secret)
    {
        var handler = new JwtSecurityTokenHandler();
        var parameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        return handler.ValidateToken(tokenString, parameters, out _);
    }

    [Fact]
    public void Constructor_MissingJwtSecret_ThrowsInvalidOperationException()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", null);

            // Act
            var act = () => new TokenService();

            // Assert
            var ex = Assert.Throws<InvalidOperationException>(act);
            Assert.Equal("JWT_SECRET ist nicht gesetzt!", ex.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateAccessToken_Employee_ReturnsJwtWithUserClaims()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();
            var user = new User
            {
                UserId = Guid.NewGuid(),
                Username = "lehrer1",
                FirstName = "Max",
                LastName = "Mustermann",
                Role = UserRole.Employee,
                Employee = new Employee()
            };

            // Act
            var token = service.GenerateAccessToken(user);

            // Assert
            var principal = ValidateJwt(token, ValidJwtSecret);
            Assert.Equal(user.UserId.ToString(), principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
            Assert.Equal("lehrer1", principal.FindFirst(ClaimTypes.Name)?.Value);
            Assert.Equal("Max", principal.FindFirst("FirstName")?.Value);
            Assert.Equal("Mustermann", principal.FindFirst("LastName")?.Value);
            Assert.Equal(UserRole.Employee.ToString(), principal.FindFirst(ClaimTypes.Role)?.Value);
            Assert.Null(principal.FindFirst("ClassName"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateAccessToken_StudentWithClass_IncludesClassNameClaim()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();
            var userId = Guid.NewGuid();
            var user = new User
            {
                UserId = userId,
                Username = "anna",
                FirstName = "Anna",
                LastName = "Schueler",
                Role = UserRole.Student,
                Student = new Student
                {
                    UserId = userId,
                    Class = new Class
                    {
                        ClassId = Guid.NewGuid(),
                        ClassName = "5AHIT"
                    }
                }
            };

            // Act
            var token = service.GenerateAccessToken(user);

            // Assert
            var principal = ValidateJwt(token, ValidJwtSecret);
            Assert.Equal(userId.ToString(), principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
            Assert.Equal("anna", principal.FindFirst(ClaimTypes.Name)?.Value);
            Assert.Equal(UserRole.Student.ToString(), principal.FindFirst(ClaimTypes.Role)?.Value);
            Assert.Equal("5AHIT", principal.FindFirst("ClassName")?.Value);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateRefreshToken_ReturnsNonEmptyBase64String()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();

            // Act
            var token = service.GenerateRefreshToken();

            // Assert
            Assert.False(string.IsNullOrWhiteSpace(token));
            Assert.Equal(64, Convert.FromBase64String(token).Length);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateAccessToken_StudentWithoutClass_OmitsClassNameClaim()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();
            var userId = Guid.NewGuid();
            var user = new User
            {
                UserId = userId,
                Username = "anna.ohne",
                FirstName = "Anna",
                LastName = "Ohne",
                Role = UserRole.Student,
                Student = new Student
                {
                    UserId = userId,
                    Class = null
                }
            };

            // Act
            var token = service.GenerateAccessToken(user);

            // Assert
            var principal = ValidateJwt(token, ValidJwtSecret);
            Assert.Equal(UserRole.Student.ToString(), principal.FindFirst(ClaimTypes.Role)?.Value);
            Assert.Null(principal.FindFirst("ClassName"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateAccessToken_SetsExpiryApproximately15MinutesInFuture()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();
            var user = new User
            {
                UserId = Guid.NewGuid(),
                Username = "timer",
                FirstName = "Tim",
                LastName = "Test",
                Role = UserRole.Employee
            };

            var before = DateTime.UtcNow;

            // Act
            var tokenString = service.GenerateAccessToken(user);

            // Assert
            var after = DateTime.UtcNow;
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokenString);
            Assert.InRange(jwt.ValidTo, before.AddMinutes(14).AddSeconds(30), after.AddMinutes(15).AddSeconds(30));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateRefreshToken_CalledTwice_ReturnsDistinctTokens()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();

            // Act
            var token1 = service.GenerateRefreshToken();
            var token2 = service.GenerateRefreshToken();

            // Assert
            Assert.NotEqual(token1, token2);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateAccessToken_Administrator_ReturnsJwtWithAdministratorRoleAndNoClassClaim()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();
            var user = new User
            {
                UserId = Guid.NewGuid(),
                Username = "sysadmin",
                FirstName = "System",
                LastName = "Admin",
                Role = UserRole.Administrator
            };

            // Act
            var token = service.GenerateAccessToken(user);

            // Assert
            var principal = ValidateJwt(token, ValidJwtSecret);
            Assert.Equal(user.UserId.ToString(), principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
            Assert.Equal(UserRole.Administrator.ToString(), principal.FindFirst(ClaimTypes.Role)?.Value);
            Assert.Null(principal.FindFirst("ClassName"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }

    [Fact]
    public void GenerateAccessToken_StudentWithWhitespaceClassName_OmitsClassNameClaim()
    {
        // Arrange
        var originalSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", ValidJwtSecret);
            var service = new TokenService();
            var userId = Guid.NewGuid();
            var user = new User
            {
                UserId = userId,
                Username = "anna.blank",
                FirstName = "Anna",
                LastName = "Blank",
                Role = UserRole.Student,
                Student = new Student
                {
                    UserId = userId,
                    Class = new Class
                    {
                        ClassId = Guid.NewGuid(),
                        ClassName = "   "
                    }
                }
            };

            // Act
            var token = service.GenerateAccessToken(user);

            // Assert
            var principal = ValidateJwt(token, ValidJwtSecret);
            Assert.Null(principal.FindFirst("ClassName"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JWT_SECRET", originalSecret);
        }
    }
}