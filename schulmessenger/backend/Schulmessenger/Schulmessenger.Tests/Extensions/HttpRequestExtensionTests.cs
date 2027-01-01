using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Schulmessenger.Api.Extensions;

namespace Schulmessenger.Tests.Extensions;

/// <summary>
/// Unit-Tests für das Auslesen und Validieren des X-Connection-Id-Headers in HttpRequestExtension.
/// </summary>
public class HttpRequestExtensionTests
{
    [Fact]
    public void GetConnectionId_ValidHeader_ReturnsConnectionId()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        const string expectedConnectionId = "conn-abc-123";
        httpContext.Request.Headers["X-Connection-Id"] = expectedConnectionId;

        // Act
        var result = httpContext.Request.GetConnectionId();

        // Assert
        Assert.Equal(expectedConnectionId, result);
    }

    [Fact]
    public void GetConnectionId_MissingHeader_ThrowsBadHttpRequestException()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();

        // Act
        Action act = () => httpContext.Request.GetConnectionId();

        // Assert
        var exception = Assert.Throws<BadHttpRequestException>(act);
        Assert.Equal("Keine Websocket-Verbindung aktiv!", exception.Message);
    }

    [Fact]
    public void GetConnectionId_MultipleHeaders_ThrowsBadHttpRequestException()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Connection-Id"] = new StringValues(["conn-1", "conn-2"]);

        // Act
        Action act = () => httpContext.Request.GetConnectionId();

        // Assert
        var exception = Assert.Throws<BadHttpRequestException>(act);
        Assert.Equal("Es darf nur eine X-Connection-Id übermittelt werden!", exception.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void GetConnectionId_EmptyOrWhitespaceHeader_ThrowsBadHttpRequestException(string headerValue)
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Connection-Id"] = headerValue;

        // Act
        Action act = () => httpContext.Request.GetConnectionId();

        // Assert
        var exception = Assert.Throws<BadHttpRequestException>(act);
        Assert.Equal("Die X-Connection-Id darf nicht leer sein!", exception.Message);
    }
}