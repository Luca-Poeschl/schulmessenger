using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Interfaces.Db;

/// <summary>
/// Datenbank-Kontraktschnittstelle für Entity-Framework-Zugriffe innerhalb der Anwendungsschicht.
/// </summary>
public interface ISchulmessengerDbContext
{
    public DbSet<Chat> Chat { get; }
    public DbSet<Message> Message { get; }
    public DbSet<User> User { get; }
    public DbSet<Student> Student { get; }
    public DbSet<Employee> Employee { get; }
    public DbSet<UserChat> UserChat { get; }
    public DbSet<Class> Class { get; }
    public DbSet<RefreshToken> RefreshToken { get; }
    public DbSet<MessageAttachment> MessageAttachment { get; }
    
    public DatabaseFacade Database { get; }
    /// <summary>
    /// Speichert alle ausstehenden Änderungen in der Datenbank.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Speichervorgangs.</param>
    /// <returns>Anzahl der geschriebenen Datenbankzeilen.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}