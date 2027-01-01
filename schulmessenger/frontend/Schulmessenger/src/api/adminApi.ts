import { fetchWrapper } from "./fetchWrapper";

/**
 * Ruft die allgemeinen Kennzahlen für das Admin-Dashboard ab.
 * @returns Aktuelle Statistiken zu Nachrichten, Benutzern und verwaisten Dateien.
 * @throws Error Bei fehlender Berechtigung, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getAdminStats() {
    return await fetchWrapper('/api/Admin/stats')
}

/**
 * Listet alle verwaisten Dateianhänge ohne zugehörige Nachricht auf.
 * @returns Liste der verwaisten Dateianhänge.
 * @throws Error Bei fehlender Berechtigung, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getOrphanedAttachments() {
    return await fetchWrapper('/api/Admin/attachments/orphaned')
}

/**
 * Löscht alle verwaisten Dateianhänge dauerhaft über das Backend.
 * @returns Anzahl der gelöschten Dateien.
 * @throws Error Bei fehlender Berechtigung, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function deleteOrphanedAttachments() {
    return await fetchWrapper('/api/Admin/attachments/orphaned', { method: 'DELETE' })
}

/**
 * Lädt alle inaktiven Benutzer, die nicht mehr im LDAP geführt werden.
 * @returns Liste der inaktiven Benutzerkonten.
 * @throws Error Bei nicht erreichbarem LDAP, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getInactiveUsers() {
    return await fetchWrapper('/api/Admin/users/inactive')
}

/**
 * Löscht alle erkannten inaktiven Benutzer über die Admin-API.
 * @returns Anzahl der entfernten Benutzer.
 * @throws Error Bei Server-, Berechtigungs- oder Netzwerkfehler (über fetchWrapper).
 */
export async function deleteInactiveUsers() {
    return await fetchWrapper('/api/Admin/users/inactive', { method: 'DELETE' })
}

/**
 * Stößt die Synchronisation von Klassen und Klassengruppen manuell an.
 * @returns Zusammenfassung der erstellten Klassen sowie erstellten und archivierten Klassengruppen.
 * @throws Error Bei KlaTapp-, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function syncClassGroups() {
    return await fetchWrapper('/api/Admin/classgroups/sync', { method: 'POST' })
}