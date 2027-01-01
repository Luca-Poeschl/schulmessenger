import type { Message } from "../types/message";
import { fetchWrapper } from "./fetchWrapper";

/**
 * Lädt den Nachrichtenverlauf eines Chats über die API.
 * @param chatId ID des Chats.
 * @returns Chronologisch sortierte Nachrichtenliste inklusive Anhängen.
 * @throws Error Bei fehlender Mitgliedschaft, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getMessages(chatId: string): Promise<Message[]> {
    return await fetchWrapper(`/api/Message/${chatId}`);
}

/**
 * Löscht eine Nachricht über die API und gibt die aktualisierte Nachricht zurück.
 * @param messageId ID der zu löschenden Nachricht.
 * @returns Die als gelöscht markierte Nachricht.
 * @throws Error Bei fehlender Berechtigung, nicht gefundener Nachricht oder Netzwerkfehler (über fetchWrapper).
 */
export async function deleteMessage(messageId: string): Promise<Message> { // Nach Auth keine senderId mehr
    return await fetchWrapper(`/api/Message/${messageId}`, {
        method: "DELETE",
    });
}