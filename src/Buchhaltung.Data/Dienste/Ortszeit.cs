namespace Buchhaltung.Data.Dienste;

/// <summary>Umrechnung zwischen UTC (gespeichert) und österreichischer Zeit (angezeigt und eingegeben).</summary>
public static class Ortszeit
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public static DateTime AusUtc(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public static DateTime NachUtc(DateOnly tag, TimeOnly uhrzeit) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(tag.ToDateTime(uhrzeit), DateTimeKind.Unspecified), Zone);

    public static DateOnly Heute(TimeProvider zeit) => DateOnly.FromDateTime(AusUtc(zeit.GetUtcNow().UtcDateTime));
}
