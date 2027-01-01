using System.Security.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Schulmessenger.Api.ExceptionHandlers;

namespace Schulmessenger.Tests.ExceptionHandlers;

/// <summary>
/// Unit-Tests für die Zuordnung von Exceptions auf HTTP-Statuscodes und ProblemDetails im GlobalExceptionHandler.
/// </summary>
public class GlobalExceptionHandlerTests
{
    private readonly Mock<ILogger<GlobalExceptionHandler>> _loggerMock = new();
    private readonly Mock<IProblemDetailsService> _problemDetailsServiceMock = new();
    private readonly GlobalExceptionHandler _handler;

    public GlobalExceptionHandlerTests()
    {
        _handler = new GlobalExceptionHandler(_loggerMock.Object, _problemDetailsServiceMock.Object);
    }

    public static TheoryData<Exception, int, string> MappedExceptionCases => new()
    {
        { new ArgumentException("Ungültiges Argument"), StatusCodes.Status400BadRequest, "Ungültige Eingabe." },
        { new ArgumentNullException("param", "Parameter darf nicht null sein"), StatusCodes.Status400BadRequest, "Ungültige Eingabe." },
        { new InvalidOperationException("Aktion nicht erlaubt"), StatusCodes.Status400BadRequest, "Aktion war nicht möglich." },
        { new BadHttpRequestException("Header fehlt"), StatusCodes.Status400BadRequest, "Ungültige Anfrage." },
        { new AuthenticationException("Ungültige Anmeldedaten"), StatusCodes.Status401Unauthorized, "Fehler beim Anmelden" },
        { new SecurityTokenException("Token abgelaufen"), StatusCodes.Status401Unauthorized, "Fehler beim Anmelden" },
        { new UnauthorizedAccessException("Kein Zugriff"), StatusCodes.Status403Forbidden, "Zugriff verweigert." },
        { new KeyNotFoundException("Eintrag nicht gefunden"), StatusCodes.Status404NotFound, "Nicht gefunden." }
    };

    [Theory]
    [MemberData(nameof(MappedExceptionCases))]
    public async Task TryHandleAsync_MapsKnownExceptionsToExpectedStatusCodes(
        Exception exception,
        int expectedStatusCode,
        string expectedTitle)
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/chats/123";

        ProblemDetailsContext? capturedContext = null;
        _problemDetailsServiceMock
            .Setup(s => s.TryWriteAsync(It.IsAny<ProblemDetailsContext>()))
            .Callback<ProblemDetailsContext>(context => capturedContext = context)
            .ReturnsAsync(true);

        // Act
        var handled = await _handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

        // Assert
        Assert.True(handled);
        Assert.Equal(expectedStatusCode, httpContext.Response.StatusCode);

        Assert.NotNull(capturedContext);
        Assert.Same(httpContext, capturedContext.HttpContext);
        Assert.Same(exception, capturedContext.Exception);
        Assert.Equal(expectedStatusCode, capturedContext.ProblemDetails.Status);
        Assert.Equal(expectedTitle, capturedContext.ProblemDetails.Title);
        Assert.Equal(exception.Message, capturedContext.ProblemDetails.Detail);
        Assert.Equal("/api/chats/123", capturedContext.ProblemDetails.Instance);
    }

    [Fact]
    public async Task TryHandleAsync_UnhandledException_Returns500WithGenericDetailMessage()
    {
        // Arrange
        const string internalErrorMessage = "Secret SQL connection details failed";
        var exception = new Exception(internalErrorMessage);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/messages/send";

        ProblemDetailsContext? capturedContext = null;
        _problemDetailsServiceMock
            .Setup(s => s.TryWriteAsync(It.IsAny<ProblemDetailsContext>()))
            .Callback<ProblemDetailsContext>(context => capturedContext = context)
            .ReturnsAsync(true);

        // Act
        var handled = await _handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

        // Assert
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, httpContext.Response.StatusCode);

        Assert.NotNull(capturedContext);
        Assert.Same(exception, capturedContext.Exception);
        Assert.Equal(StatusCodes.Status500InternalServerError, capturedContext.ProblemDetails.Status);
        Assert.Equal("Interner Serverfehler.", capturedContext.ProblemDetails.Title);
        Assert.Equal("Ein unerwarteter Serverfehler ist aufgetreten.", capturedContext.ProblemDetails.Detail);
        Assert.DoesNotContain(internalErrorMessage, capturedContext.ProblemDetails.Detail);
        Assert.Equal("/api/messages/send", capturedContext.ProblemDetails.Instance);
    }

    [Fact]
    public async Task TryHandleAsync_WhenProblemDetailsServiceReturnsFalse_ReturnsFalse()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        _problemDetailsServiceMock
            .Setup(s => s.TryWriteAsync(It.IsAny<ProblemDetailsContext>()))
            .ReturnsAsync(false);

        // Act
        var handled = await _handler.TryHandleAsync(httpContext, new ArgumentException("Test"), CancellationToken.None);

        // Assert
        Assert.False(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, httpContext.Response.StatusCode);
    }
}