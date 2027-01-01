namespace Schulmessenger.Application.Models;

public record AdminClassGroupSyncResultDto(
    IReadOnlyCollection<ChatOnSyncResultDto> CreatedClassGroups,
    IReadOnlyCollection<ChatOnSyncResultDto> ArchivedClassGroups,
    IReadOnlyCollection<ClassDto> CreatedClasses);