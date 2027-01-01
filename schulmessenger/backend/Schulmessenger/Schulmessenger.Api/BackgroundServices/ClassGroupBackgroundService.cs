using Microsoft.AspNetCore.SignalR;
using Schulmessenger.Api.Helpers;
using Schulmessenger.Api.Hubs;
using Schulmessenger.Application.Interfaces.Services;

namespace Schulmessenger.Api.BackgroundServices;

/// <summary>
/// Hintergrunddienst für die tägliche automatische Synchronisation der Klassen und Klassengruppen um 04:00 Uhr.
/// </summary>
public class ClassGroupBackgroundService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ClassGroupBackgroundService> logger,
    IHubContext<SchulmessengerHub> schulmessengerHub,
    BackgroundScheduleHelper backgroundScheduleHelper) : BackgroundService
{
    /// <summary>
    /// Führt beim Start sofort einen Sync aus und plant anschließend jeden weiteren Lauf für 04:00 Uhr Ortszeit.
    /// </summary>
    /// <param name="cancellationToken">Token zum Stoppen des Hintergrunddienstes beim Herunterfahren.</param>
    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation($"ClassGroupBackgroundService gestartet (Zeitzone: {timeProvider.LocalTimeZone.Id}");

        try
        {
            await RunSyncAsync(cancellationToken);

            while (!cancellationToken.IsCancellationRequested)
            {
                var delay = backgroundScheduleHelper.GetDelayUntilNextRun(timeProvider, new TimeOnly(4, 0));
                logger.LogInformation($"Nächster Klassengruppen-Sync in {delay}");

                await Task.Delay(delay, timeProvider, cancellationToken);
                await RunSyncAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("ClassGroupBackgroundService beendet.");
        }
    }

    /// <summary>
    /// Führt eine Klassensynchronisation durch und benachrichtigt betroffene Gruppen über SignalR.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen der Synchronisation.</param>
    private async Task RunSyncAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var classGroupSyncService = scope.ServiceProvider.GetRequiredService<IClassGroupSyncService>();

            var syncResult = await classGroupSyncService.SyncClassGroups(cancellationToken);

            foreach (var systemMessage in syncResult.SystemMessages)
            {
                await schulmessengerHub.Clients.Group(systemMessage.ChatId.ToString())
                    .SendAsync("ReceiveMessage", systemMessage, cancellationToken);
            }

            foreach (var archivedChatId in syncResult.ArchivedChatIds)
            {
                await schulmessengerHub.Clients.Group(archivedChatId.ToString())
                    .SendAsync("ChatSystemArchived", archivedChatId, cancellationToken);
            }

            logger.LogInformation("Klassengruppen-Sync erfolgreich abgeschlossen.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fehler beim Synchronisieren der Klassengruppen.");
        }
    }
}