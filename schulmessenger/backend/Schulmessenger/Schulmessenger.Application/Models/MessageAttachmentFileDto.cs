namespace Schulmessenger.Application.Models;

public record MessageAttachmentFileDto(byte[] Data, string ContentType, string FileName);