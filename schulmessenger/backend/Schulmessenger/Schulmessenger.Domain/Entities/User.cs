namespace Schulmessenger.Domain.Entities;

public class User
{
    public Guid UserId { get; set; }
    public required string Username { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public UserRole Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastLoginAt { get; set; }

    public ICollection<Message> Messages { get; } = [];
    public ICollection<UserChat> UserChats { get; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; } = [];

    public Employee? Employee { get; set; }
    public Student? Student { get; set; }
    
    public ICollection<MessageAttachment> MessageAttachments { get; } = [];
}