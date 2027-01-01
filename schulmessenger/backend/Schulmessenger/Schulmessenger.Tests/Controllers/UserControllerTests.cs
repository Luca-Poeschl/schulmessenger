using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Schulmessenger.Api.Controllers;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Controllers;

/// <summary>
/// Unit-Tests für den UserController zur gefilterten Benutzerabfrage.
/// </summary>
public class UserControllerTests
{
    private readonly Mock<IUserService> _userServiceMock = new();
    private readonly UserController _controller;

    public UserControllerTests()
    {
        _controller = new UserController(_userServiceMock.Object);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetUsers_CallsServiceAndReturnsOk(bool withExcludedChatId)
    {
        // Arrange
        var senderId = Guid.NewGuid();
        Guid? excludedChatId = withExcludedChatId ? Guid.NewGuid() : null;
        using var cts = new CancellationTokenSource();
        IReadOnlyList<UserDto> expectedUsers =
        [
            new(Guid.NewGuid(), "Anna", "Muster", UserRole.Student, "10A"),
            new(Guid.NewGuid(), "Tom", "Lehrer", UserRole.Employee, null)
        ];

        _controller.ControllerContext = ControllerTestHelper.CreateControllerContext(
            ControllerTestHelper.CreateUserPrincipal(senderId));
        _userServiceMock
            .Setup(s => s.GetFilteredUsers(senderId, excludedChatId, cts.Token))
            .ReturnsAsync(expectedUsers);

        // Act
        var result = await _controller.GetUsers(excludedChatId, cts.Token);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedUsers, okResult.Value);
        _userServiceMock.Verify(s => s.GetFilteredUsers(senderId, excludedChatId, cts.Token), Times.Once);
    }
}