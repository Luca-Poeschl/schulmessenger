/**
 * Formatiert ein Datum als ausgeschriebenen deutschen Wochentag mit Datum für Tagesbanner im Chat.
 * @param date Zu formatierendes Datumsobjekt oder null.
 * @returns Formatiertes deutsches Datum oder null.
 */
export function formatMessageDate(date: Date | null): string | null {
    if (!date) return null;

    return date.toLocaleDateString("de-DE", {
        weekday: "long",
        day: "2-digit",
        month: "2-digit",
        year: "numeric"
    });
}