using Schulmessenger.Application.Models;
using Schulmessenger.Application.Services;
using Schulmessenger.Domain.Entities;
using Schulmessenger.Tests.Common;

namespace Schulmessenger.Tests.Services;

/// <summary>
/// Unit-Tests für das Abrufen und Sortieren der Schulklassen im ClassService.
/// </summary>
public class ClassServiceTests
{
    [Fact]
    public async Task GetClasses_EmptyDatabase_ReturnsEmptyList()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var service = new ClassService(db);

        // Act
        var result = await service.GetClasses();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetClasses_MultipleClasses_ReturnsClassesOrderedByNameDescending()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        var class1 = new Class { ClassId = Guid.NewGuid(), ClassName = "1AHIT" };
        var class5 = new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" };
        var class3 = new Class { ClassId = Guid.NewGuid(), ClassName = "3AHIT" };

        db.Class.AddRange(class1, class5, class3);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new ClassService(db);

        // Act
        var result = await service.GetClasses();

        // Assert
        Assert.Equal(3, result.Count);
        Assert.Equal(["5AHIT", "3AHIT", "1AHIT"], result.Select(c => c.ClassName).ToArray());
        Assert.Equal(
            [
                new ClassDto(class5.ClassId, "5AHIT"),
                new ClassDto(class3.ClassId, "3AHIT"),
                new ClassDto(class1.ClassId, "1AHIT")
            ],
            result);
    }

    [Fact]
    public async Task GetClasses_OrdersBfsClassesFirstThenRemainingDescending()
    {
        // Arrange
        await using var db = TestDbContextFactory.Create();
        db.Class.AddRange(
            new Class { ClassId = Guid.NewGuid(), ClassName = "1AHIT" },
            new Class { ClassId = Guid.NewGuid(), ClassName = "BFS24" },
            new Class { ClassId = Guid.NewGuid(), ClassName = "5AHIT" },
            new Class { ClassId = Guid.NewGuid(), ClassName = "BFS25" },
            new Class { ClassId = Guid.NewGuid(), ClassName = "FS25" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new ClassService(db);

        // Act
        var result = await service.GetClasses();

        // Assert
        Assert.Equal(["BFS25", "BFS24", "FS25", "5AHIT", "1AHIT"], result.Select(c => c.ClassName).ToArray());
    }
}