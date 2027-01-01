using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Schulmessenger.Persistence.MSSQL.Db;

namespace Schulmessenger.Tests.Common;

/// <summary>
/// Eigener Test-DbContext auf Basis von SQLite In-Memory für schnelle Datenbanktests ohne SQL Server.
/// </summary>
public sealed class TestSchulmessengerDbContext : SchulmessengerDbContext
{
    private readonly SqliteConnection _connection;

    internal TestSchulmessengerDbContext(
        DbContextOptions<TestSchulmessengerDbContext> options,
        SqliteConnection connection) : base(options)
    {
        _connection = connection;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // SQLite kennt keine Schemas wie "schulmessenger" aus MSSQL
        modelBuilder.HasDefaultSchema(null);

        // SQLite unterstützt kein direktes Sortieren nach DateTimeOffset -> als Zahl speichern
        var dateTimeOffsetConverter = new DateTimeOffsetToBinaryConverter();
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (clrType == typeof(DateTimeOffset))
                {
                    property.SetValueConverter(dateTimeOffsetConverter);
                }
            }
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _connection.Dispose();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

/// <summary>
/// Erstellt isolierte SQLite-In-Memory-Datenbankinstanzen inklusive Schema für Unit-Tests.
/// </summary>
public static class TestDbContextFactory
{
    /// <summary>
    /// Erzeugt eine neue In-Memory-SQLite-Verbindung mit angelegtem Datenbankschema für einen isolierten Test.
    /// </summary>
    /// <returns>Initialisierter TestSchulmessengerDbContext.</returns>
    public static TestSchulmessengerDbContext Create()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();

        var options = new DbContextOptionsBuilder<TestSchulmessengerDbContext>()
            .UseSqlite(connection)
            .Options;

        var context = new TestSchulmessengerDbContext(options, connection);
        context.Database.EnsureCreated();
        return context;
    }
}