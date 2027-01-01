using Schulmessenger.Api.Helpers;
using Schulmessenger.Application.Interfaces.Services;

namespace Schulmessenger.Api.BackgroundServices;

/// <summary>
/// Hintergrunddienst zur täglichen Bereinigung ausgetretener Benutzer um 03:45 Uhr.
/// </summary>
public class UserCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<UserCleanupBackgroundService> logger,
    BackgroundScheduleHelper backgroundScheduleHelper) : BackgroundService
{
    /// <summary>
    /// Führt beim Start einen Cleanup-Lauf aus und wiederholt ihn täglich um 03:45 Uhr Ortszeit.
    /// </summary>
    /// <param name="cancellationToken">Token zum Beenden des Hintergrunddienstes.</param>
    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "UserCleanupBackgroundService gestartet (Zeitzone: {TimeZone})",
            timeProvider.LocalTimeZone.Id);

        try
        {
            await RunCleanupAsync(cancellationToken);

            while (!cancellationToken.IsCancellationRequested)
            {
                var delay = backgroundScheduleHelper.GetDelayUntilNextRun(timeProvider, new TimeOnly(3, 45));
                logger.LogInformation("Nächster User-Cleanup in {Delay}.", delay);

                await Task.Delay(delay, timeProvider, cancellationToken);
                await RunCleanupAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("UserCleanupBackgroundService beendet.");
        }
    }

    /// <summary>
    /// Führt einen einzelnen Benutzer-Cleanup im eigenen DI-Scope aus und protokolliert unerwartete Fehler.
    /// </summary>
    /// <param name="cancellationToken">Token zum Abbrechen des Bereinigungslaufs.</param>
    private async Task RunCleanupAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var userCleanupService = scope.ServiceProvider.GetRequiredService<IUserCleanupService>();
            await userCleanupService.CleanupDeletedUsers(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fehler beim User-Cleanup.");
        }
    }
}