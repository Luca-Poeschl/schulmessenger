namespace Schulmessenger.Api.Helpers;

/// <summary>
/// Hilfsklasse zur Berechnung von Wartezeiten für geplante Hintergrunddienste unter Berücksichtigung der Ortszeitzone.
/// </summary>
public class BackgroundScheduleHelper()
{
    /// <summary>
    /// Berechnet die Zeitspanne bis zum nächsten Erreichen der angegebenen lokalen Uhrzeit.
    /// </summary>
    /// <param name="timeProvider">Zeitquelle inklusive Ziel-Zeitzone.</param>
    /// <param name="scheduledTime">Tägliche geplante Ausführungszeit in Ortszeit.</param>
    /// <returns>Positive Wartezeit als TimeSpan bis zum nächsten Lauf.</returns>
    public TimeSpan GetDelayUntilNextRun(TimeProvider timeProvider, TimeOnly scheduledTime)
    {
        var utcNow = timeProvider.GetUtcNow();
        var localNow = TimeZoneInfo.ConvertTime(utcNow, timeProvider.LocalTimeZone);

        var nextRunLocal = new DateTime(localNow.Year, localNow.Month, localNow.Day, scheduledTime.Hour,
            scheduledTime.Minute, 0);

        if (localNow.DateTime >= nextRunLocal)
        {
            nextRunLocal = nextRunLocal.AddDays(1);
        }

        var nextRunUtc = TimeZoneInfo.ConvertTimeToUtc(nextRunLocal, timeProvider.LocalTimeZone);

        return nextRunUtc - utcNow.UtcDateTime;
    }
}