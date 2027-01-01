using System.Security.Authentication;

namespace Schulmessenger.Api.Extensions;

/// <summary>
/// Erweiterungsmethoden für SignalR-spezifische Header-Prüfungen an HTTP-Anfragen.
/// </summary>
public static class HttpRequestExtension
{
    /// <summary>
    /// Liest und validiert den X-Connection-Id-Header der aktiven SignalR-Verbindung.
    /// </summary>
    /// <param name="request">Eingehende HTTP-Anfrage.</param>
    /// <returns>Nicht-leere SignalR-Connection-ID aus dem Request-Header.</returns>
    /// <exception cref="BadHttpRequestException">Header fehlt, ist leer oder wurde mehrfach übermittelt.</exception>
    public static string GetConnectionId(this HttpRequest request)
    {
        if (request.Headers.TryGetValue("X-Connection-Id", out var connectionId))
        {
            if (connectionId.Count > 1)
                throw new BadHttpRequestException("Es darf nur eine X-Connection-Id übermittelt werden!");

            if (string.IsNullOrWhiteSpace(connectionId.ToString()))
                throw new BadHttpRequestException("Die X-Connection-Id darf nicht leer sein!");

            return connectionId!;
        }

        throw new BadHttpRequestException("Keine Websocket-Verbindung aktiv!");
    }
}