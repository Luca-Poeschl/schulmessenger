namespace Schulmessenger.Api.TimeProviders;

/// <summary>
/// TimeProvider-Implementierung, die die konfigurierte Schul-Zeitzone als Ortszeit bereitstellt.
/// </summary>
public class SchoolTimeProvider(TimeZoneInfo localTimeZone) : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone => localTimeZone;
}