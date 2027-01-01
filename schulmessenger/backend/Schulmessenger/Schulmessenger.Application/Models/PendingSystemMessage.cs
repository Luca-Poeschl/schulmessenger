namespace Schulmessenger.Application.Models;

public record PendingSystemMessage(Guid ChatId, string Content);