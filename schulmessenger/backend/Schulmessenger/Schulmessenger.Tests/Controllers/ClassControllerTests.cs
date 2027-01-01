using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Schulmessenger.Api.Controllers;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;

namespace Schulmessenger.Tests.Controllers;

/// <summary>
/// Unit-Tests für den ClassController zum Abrufen verfügbarer Schulklassen.
/// </summary>
public class ClassControllerTests
{
    private readonly Mock<IClassService> _classServiceMock = new();
    private readonly ClassController _controller;

    public ClassControllerTests()
    {
        _controller = new ClassController(_classServiceMock.Object);
    }

    [Fact]
    public async Task GetClasses_ReturnsOkWithClasses()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        IReadOnlyCollection<ClassDto> expectedClasses =
        [
            new(Guid.NewGuid(), "10A"),
            new(Guid.NewGuid(), "10B")
        ];
        _classServiceMock
            .Setup(s => s.GetClasses(cts.Token))
            .ReturnsAsync(expectedClasses);

        // Act
        var result = await _controller.GetClasses(cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedClasses, okResult.Value);
        _classServiceMock.Verify(s => s.GetClasses(cts.Token), Times.Once);
    }
}