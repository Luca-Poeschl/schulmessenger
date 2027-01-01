import type { UserInChatMemberList } from "../types/userInChatMembersList";
import { fetchWrapper } from "./fetchWrapper";

/**
 * Ruft auswählbare Benutzer für Chat-Erstellung oder Gruppeneinladung über die API ab.
 * @param excludedChatId Optionale Chat-ID, deren bestehende Mitglieder ausgeschlossen werden.
 * @returns Gefilterte Benutzerliste ohne den aktuellen Benutzer und ohne vorhandene Chat-Mitglieder.
 * @throws Error Bei abgelaufener Session, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getFilteredUsers(excludedChatId?: string): Promise<UserInChatMemberList[]> {
    return await fetchWrapper("/api/User/filtered" + (excludedChatId ? `?excludedChatId=${excludedChatId}` : ""));
}