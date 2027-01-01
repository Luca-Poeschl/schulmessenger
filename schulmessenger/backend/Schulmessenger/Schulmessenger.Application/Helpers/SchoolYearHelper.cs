namespace Schulmessenger.Application.Helpers;

/// <summary>
/// Berechnet das aktuelle Schuljahr anhand des Systemdatums.
/// </summary>
public static class SchoolYearHelper
{
    /// <summary>
    /// Gibt das aktuelle Schuljahr im Format JJJJ/JJJJ zurück (Wechsel ab September).
    /// </summary>
    /// <param name="timeProvider">Zeitquelle zur Bestimmung des lokalen Datums.</param>
    /// <returns>Aktuelles Schuljahr als String, z. B. 2026/2027.</returns>
    public static string GetCurrentSchoolYear(TimeProvider timeProvider)
    {
        var now = timeProvider.GetLocalNow();
        var startYear = now.Month >= 9 ? now.Year : now.Year - 1;
        return $"{startYear}/{startYear + 1}";
    }
}