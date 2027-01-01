/**
 * Formatiert einen Zeitstempel als deutsche Uhrzeit im Format HH:MM.
 * @param dateString ISO-Zeitstempel als String oder null.
 * @returns Formatierte Uhrzeit oder null.
 */
export function formatMessageTime(dateString: string | null): string | null {
    if(!dateString) return null;

    const date: Date = new Date(dateString);

    return date.toLocaleTimeString("de-DE", {
        hour: "2-digit",
        minute: "2-digit"
    });
}