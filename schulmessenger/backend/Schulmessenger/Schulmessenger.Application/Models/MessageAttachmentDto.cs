namespace Schulmessenger.Application.Models;

public record MessageAttachmentDto(Guid AttachmentId, string FileName, long FileSize, string ContentType);