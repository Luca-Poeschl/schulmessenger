namespace Schulmessenger.Application.Models;

public record AdminStats(
    int MessagesToday,
    int MessagesTotal,
    int UsersTotal,
    int OrphanedFiles,
    long OrphanedFilesSize,
    int? InactiveUsers);