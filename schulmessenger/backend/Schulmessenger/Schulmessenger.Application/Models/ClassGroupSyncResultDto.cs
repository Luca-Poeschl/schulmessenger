namespace Schulmessenger.Application.Models;

public record ClassGroupSyncResultDto(
    IReadOnlyCollection<MessageDto> SystemMessages,
    IReadOnlyCollection<Guid> ArchivedChatIds,
    AdminClassGroupSyncResultDto AdminClassGroupSyncResultDto);