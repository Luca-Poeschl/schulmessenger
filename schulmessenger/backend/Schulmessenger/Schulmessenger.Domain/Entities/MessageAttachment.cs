namespace Schulmessenger.Domain.Entities;

public class MessageAttachment
{
    public Guid AttachmentId { get; set; }
    public required string FileName { get; set; }
    public long FileSize { get; set; }
    public required string ContentType { get; set; }
    public required byte[] Data { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    
    public Guid? MessageId { get; set; }
    public Message? Message { get; set; }
    
    public Guid ChatId { get; set; }
    public Chat Chat { get; set; } = null!;
    
    public Guid? UserId { get; set; }
    public User? User { get; set; }
}