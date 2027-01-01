using System.Security.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace Schulmessenger.Api.ExceptionHandlers;

/// <summary>
/// Übersetzt unbehandelte Exceptions zentral in passende HTTP-Statuscodes und ProblemDetails-Antworten.
/// </summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    /// <summary>
    /// Wandelt eine aufgetretene Exception in eine ProblemDetails-Antwort um und schreibt sie in die HTTP-Response.
    /// </summary>
    /// <param name="httpContext">Aktueller HTTP-Kontext der Anfrage.</param>
    /// <param name="exception">Abgefangene unbehandelte Exception.</param>
    /// <param name="cancellationToken">Token zum Abbrechen des Schreibvorgangs.</param>
    /// <returns>True, wenn die Fehlerantwort erfolgreich geschrieben wurde.</returns>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Unbehandelter Fehler: {Message}", exception.Message);

        var (statusCode, title) = exception switch
        {
            ArgumentException => (StatusCodes.Status400BadRequest, "Ungültige Eingabe."),
            InvalidOperationException => (StatusCodes.Status400BadRequest, "Aktion war nicht möglich."),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Ungültige Anfrage."),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "Zugriff verweigert."),
            KeyNotFoundException => (StatusCodes.Status404NotFound, "Nicht gefunden."),
            AuthenticationException => (StatusCodes.Status401Unauthorized, "Fehler beim Anmelden"),
            SecurityTokenException => (StatusCodes.Status401Unauthorized, "Fehler beim Anmelden"),
            _ => (StatusCodes.Status500InternalServerError, "Interner Serverfehler.")
        };

        httpContext.Response.StatusCode = statusCode;

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = statusCode == StatusCodes.Status500InternalServerError
                ? "Ein unerwarteter Serverfehler ist aufgetreten."
                : exception.Message,
            Instance = httpContext.Request.Path
        };

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }
}