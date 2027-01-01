using System.Net;
using System.Text;
using Schulmessenger.Application.Services;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für die HTTP-Abfrage und Normierung der Klassendaten im KlaTappService.
/// </summary>
[Collection("EnvironmentVariables")]
public class KlaTappServiceTests
{
    private const string EnvVarName = "KLATAPP_ADDRESS";

    [Fact]
    public void Constructor_MissingKlaTappAddressEnvVar_ThrowsInvalidOperationException()
    {
        // Arrange
        var original = Environment.GetEnvironmentVariable(EnvVarName);
        try
        {
            Environment.SetEnvironmentVariable(EnvVarName, null);
            using var httpClient = new HttpClient();

            // Act
            var act = () => new KlaTappService(httpClient);

            // Assert
            var ex = Assert.Throws<InvalidOperationException>(act);
            Assert.Equal("KLATAPP_ADDRESS ist nicht gesetzt!", ex.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvVarName, original);
        }
    }

    [Fact]
    public async Task GetActiveClasses_ValidJsonResponse_RequestsConfiguredAddressAndUppercasesClassNames()
    {
        // Arrange
        var original = Environment.GetEnvironmentVariable(EnvVarName);
        try
        {
            Environment.SetEnvironmentVariable(EnvVarName, "api/basedata");
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"classes":[{"id":1,"className":"bfs25a","classAlias":"BFS 25a"},{"id":2,"className":"Fs26","classAlias":"FS 26"}]}""",
                    Encoding.UTF8,
                    "application/json")
            });
            using var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://klatapp.example.local/")
            };
            var service = new KlaTappService(httpClient);

            // Act
            var result = await service.GetActiveClasses();

            // Assert
            Assert.Equal(new Uri("https://klatapp.example.local/api/basedata"), handler.LastRequestUri);
            Assert.Equal(2, result.Count);
            Assert.Contains(result, c => c.Id == 1 && c.ClassName == "BFS25A" && c.ClassAlias == "BFS 25a");
            Assert.Contains(result, c => c.Id == 2 && c.ClassName == "FS26" && c.ClassAlias == "FS 26");
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvVarName, original);
        }
    }

    [Fact]
    public async Task GetActiveClasses_NullJsonResponse_ReturnsEmptyCollection()
    {
        // Arrange
        var original = Environment.GetEnvironmentVariable(EnvVarName);
        try
        {
            Environment.SetEnvironmentVariable(EnvVarName, "api/basedata");
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("null", Encoding.UTF8, "application/json")
            });
            using var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://klatapp.example.local/")
            };
            var service = new KlaTappService(httpClient);

            // Act
            var result = await service.GetActiveClasses();

            // Assert
            Assert.Empty(result);
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvVarName, original);
        }
    }

    [Fact]
    public async Task GetActiveClasses_JsonWithNullClassesProperty_ReturnsEmptyCollection()
    {
        // Arrange
        var original = Environment.GetEnvironmentVariable(EnvVarName);
        try
        {
            Environment.SetEnvironmentVariable(EnvVarName, "api/basedata");
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            });
            using var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://klatapp.example.local/")
            };
            var service = new KlaTappService(httpClient);

            // Act
            var result = await service.GetActiveClasses();

            // Assert
            Assert.Empty(result);
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvVarName, original);
        }
    }

    [Fact]
    public async Task GetActiveClasses_HttpErrorStatus_ThrowsHttpRequestException()
    {
        // Arrange
        var original = Environment.GetEnvironmentVariable(EnvVarName);
        try
        {
            Environment.SetEnvironmentVariable(EnvVarName, "api/basedata");
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
            using var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://klatapp.example.local/")
            };
            var service = new KlaTappService(httpClient);

            // Act
            var act = () => service.GetActiveClasses();

            // Assert
            await Assert.ThrowsAsync<HttpRequestException>(act);
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvVarName, original);
        }
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            return Task.FromResult(responder(request));
        }
    }
}