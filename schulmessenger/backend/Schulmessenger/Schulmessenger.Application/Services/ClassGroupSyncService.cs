using Microsoft.EntityFrameworkCore;
using Schulmessenger.Application.Helpers;
using Schulmessenger.Application.Interfaces.Db;
using Schulmessenger.Application.Interfaces.Services;
using Schulmessenger.Application.Models;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Application.Services;

/// <summary>
/// Synchronisiert Klassen und Klassengruppen-Chats anhand von KlaTapp-Daten und Schuljahreswechseln.
/// </summary>
public class ClassGroupSyncService(
    ISchulmessengerDbContext db,
    TimeProvider timeProvider,
    IKlaTappService klaTappService,
    IMessageService messageService) : IClassGroupSyncService
{
    /// <summary>
    /// Archiviert Klassenchats vergangener Schuljahre und legt fehlende Klassen sowie aktuelle Klassenchats an.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Synchronisationslaufs.</param>
    /// <returns>Systemnachrichten, IDs archivierter Chats und Admin-Ergebnisdaten.</returns>
    /// <exception cref="InvalidOperationException">KlaTappService hat keine aktiven Klassen zurückgegeben.</exception>
    public async Task<ClassGroupSyncResultDto> SyncClassGroups(CancellationToken cancellationToken = default)
    {
        var currentClassNames = (await klaTappService.GetActiveClasses(cancellationToken))
            .Select(c => c.ClassName.Trim().ToUpperInvariant())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (currentClassNames.Count == 0)
            throw new InvalidOperationException("KlaTappService hat keine aktiven Klassen!");

        var currentSchoolYear = SchoolYearHelper.GetCurrentSchoolYear(timeProvider);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var previousClassChats = await db.Chat
                .Where(c => c.ChatType == ChatType.ClassGroup
                            && !c.IsSystemArchived
                            && c.SchoolYear != currentSchoolYear)
                .ToListAsync(cancellationToken);

            foreach (var previousClassChat in previousClassChats)
            {
                previousClassChat.IsSystemArchived = true;
            }

            var existingClasses = await db.Class
                .AsNoTracking()
                .Where(c => currentClassNames.Contains(c.ClassName))
                .ToListAsync(cancellationToken);

            var existingClassNames = existingClasses
                .Select(c => c.ClassName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var activeClasses = new List<Class>(existingClasses);

            var createdClasses = new List<Class>();
            foreach (var className in currentClassNames)
            {
                if (existingClassNames.Contains(className))
                    continue;

                var newClass = new Class()
                {
                    ClassId = Guid.NewGuid(),
                    ClassName = className,
                };

                db.Class.Add(newClass);
                activeClasses.Add(newClass);
                createdClasses.Add(newClass);
            }

            var existingClassChatIds = await db.Chat
                .Where(c => c.ChatType == ChatType.ClassGroup
                            && c.SchoolYear == currentSchoolYear)
                .Select(c => c.ClassId)
                .ToListAsync(cancellationToken);

            var createdChats = new List<Chat>();
            foreach (var classObj in activeClasses)
            {
                if (existingClassChatIds.Contains(classObj.ClassId))
                    continue;

                var newChat = new Chat()
                {
                    ChatType = ChatType.ClassGroup,
                    ClassId = classObj.ClassId,
                    SchoolYear = currentSchoolYear,
                    Name = $"{classObj.ClassName} {currentSchoolYear}"
                };

                db.Chat.Add(newChat);
                createdChats.Add(newChat);
            }

            await db.SaveChangesAsync(cancellationToken);

            var systemMessages = new List<MessageDto>();
            var archivedChatIds = new List<Guid>();
            var archivedClassGroups = new List<ChatOnSyncResultDto>();
            var createdClassGroups = new List<ChatOnSyncResultDto>();
            foreach (var archivedChat in previousClassChats)
            {
                var message = await messageService.CreateSystemMessage(
                    archivedChat.ChatId,
                    "Diese Klassengruppe wurde zum Schuljahresende automatisch archiviert.",
                    cancellationToken);
                systemMessages.Add(message);
                archivedChatIds.Add(archivedChat.ChatId);
                archivedClassGroups.Add(new ChatOnSyncResultDto(archivedChat.ChatId,
                    archivedChat.Name!)); // Klassenchats haben immer einen Namen!
            }

            foreach (var createdChat in createdChats)
            {
                var message = await messageService.CreateSystemMessage(
                    createdChat.ChatId,
                    $"Klassengruppe {createdChat.Name} wurde automatisch erstellt.",
                    cancellationToken);
                systemMessages.Add(message);
                createdClassGroups.Add(new ChatOnSyncResultDto(createdChat.ChatId, createdChat.Name!));
            }

            if (systemMessages.Count > 0) await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            var createdClassDtos = createdClasses
                .Select(c => new ClassDto(c.ClassId, c.ClassName))
                .ToList();

            var adminClassGroupSyncResultDto =
                new AdminClassGroupSyncResultDto(createdClassGroups, archivedClassGroups, createdClassDtos);
            return new ClassGroupSyncResultDto(systemMessages, archivedChatIds, adminClassGroupSyncResultDto);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// Ordnet einen Schüler beim Login der passenden Klasse samt Klassengruppe zu und aktualisiert alte Mitgliedschaften.
    /// </summary>
    /// <param name="user">Anzumeldendes Benutzerobjekt.</param>
    /// <param name="rawClassName">Aus LDAP gelesener Klassenname oder null.</param>
    /// <param name="isNewUser">Gibt an, ob der Benutzer gerade neu angelegt wurde.</param>
    /// <param name="cancellationToken">Token zum Abbrechen der Datenbankabfragen.</param>
    /// <returns>Vorgemerkte Systemnachrichten für Eintritts-, Austritts- oder Gruppenerstellungs-Hinweise.</returns>
    public async Task<IReadOnlyCollection<PendingSystemMessage>> SyncClassAndClassGroup(User user, string? rawClassName,
        bool isNewUser,
        CancellationToken cancellationToken = default)
    {
        var pendingMessages = new List<PendingSystemMessage>();
        var currentSchoolYear = SchoolYearHelper.GetCurrentSchoolYear(timeProvider);
        var className = string.IsNullOrWhiteSpace(rawClassName) ? null : rawClassName.Trim().ToUpperInvariant();

        Class? targetClass = null;
        if (user.Role == UserRole.Student && className is not null)
        {
            targetClass = await db.Class
                .FirstOrDefaultAsync(c => c.ClassName == className, cancellationToken);

            if (targetClass is null)
            {
                targetClass = new Class()
                {
                    ClassId = Guid.NewGuid(),
                    ClassName = className
                };

                db.Class.Add(targetClass);
            }

            user.Student!.Class = targetClass;
            user.Student.ClassId = targetClass.ClassId;
        }
        else if (user.Student is not null)
        {
            user.Student.Class = null;
            user.Student.ClassId = null;
        }

        List<UserChat> currentYearMemberships = [];
        if (!isNewUser)
        {
            currentYearMemberships = await db.UserChat
                .Include(uc => uc.Chat)
                .Where(uc => uc.UserId == user.UserId
                             && uc.Chat.ChatType == ChatType.ClassGroup
                             && uc.Chat.SchoolYear == currentSchoolYear)
                .ToListAsync(cancellationToken);

            foreach (var currentYearMembership in currentYearMemberships)
            {
                if (targetClass is null || currentYearMembership.Chat.ClassId != targetClass.ClassId)
                {
                    db.UserChat.Remove(currentYearMembership);
                    pendingMessages.Add(new PendingSystemMessage(
                        currentYearMembership.ChatId,
                        $"{user.FirstName} {user.LastName} wurde automatisch entfernt."));
                }
            }
        }

        if (targetClass is null)
            return pendingMessages;

        if (currentYearMemberships.Any(uc => uc.Chat.ClassId == targetClass.ClassId))
            return pendingMessages;

        var targetChat = await db.Chat
            .FirstOrDefaultAsync(c => c.ChatType == ChatType.ClassGroup
                                      && c.ClassId == targetClass.ClassId
                                      && c.SchoolYear == currentSchoolYear, cancellationToken);

        if (targetChat is null)
        {
            targetChat = new Chat()
            {
                ChatId = Guid.NewGuid(),
                ChatType = ChatType.ClassGroup,
                ClassId = targetClass.ClassId,
                SchoolYear = currentSchoolYear,
                Name = $"{targetClass.ClassName} {currentSchoolYear}"
            };

            db.Chat.Add(targetChat);
            pendingMessages.Add(new PendingSystemMessage(
                targetChat.ChatId,
                $"Klassengruppe {targetChat.Name} wurde automatisch erstellt."));
        }

        db.UserChat.Add(new UserChat()
        {
            ChatId = targetChat.ChatId,
            UserId = user.UserId
        });

        pendingMessages.Add(new PendingSystemMessage(
            targetChat.ChatId,
            $"{user.FirstName} {user.LastName} wurde automatisch hinzugefügt."));

        return pendingMessages;
    }
}