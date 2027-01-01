import type { Chat } from "../types/chat";
import type { ChatCreate } from "../types/chatCreate";
import type { MessageAttachment } from "../types/messageAttachment";
import type { UserInChatInfoMemberList } from "../types/userInChatInfoMemberList";
import type { UserOnChatCreate } from "../types/userOnChatCreate";
import { fetchWrapper } from "./fetchWrapper";

/**
 * Lädt alle Chats des angemeldeten Benutzers über die API.
 * @returns Liste aller Chats sortiert nach der letzten Aktivität.
 * @throws Error Bei abgelaufener Session, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getChats(): Promise<Chat[]> {
    return await fetchWrapper("/api/Chat");
}

/**
 * Lädt die Mitgliederliste eines bestimmten Chats über die API.
 * @param chatId ID des Chats.
 * @returns Sortierte Liste der Chat-Mitglieder.
 * @throws Error Bei fehlender Mitgliedschaft, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getChatUsers(chatId: string): Promise<UserInChatInfoMemberList[]> {
    return await fetchWrapper(`/api/Chat/${chatId}/users`);
}

/**
 * Erstellt über das Backend einen neuen Direkt- oder Gruppenchat.
 * @param newChat Daten des anzulegenden Chats inklusive ausgewählter Teilnehmer.
 * @returns Das neu angelegte Chat-Objekt vom Server.
 * @throws Error Bei ungültigen Eingaben, bereits vorhandenem Direktchat oder Netzwerkfehler (über fetchWrapper).
 */
export async function createChat(newChat: ChatCreate) { // Nach Auth keine creatorId mehr
    return await fetchWrapper(`/api/Chat`, {
        method: "POST",
        body: JSON.stringify(newChat)
    });
}

/**
 * Archiviert einen Chat persönlich für den Benutzer oder hebt die Archivierung wieder auf.
 * @param chatId ID des Chats.
 * @param archive True zum Archivieren, false zum Entarchivieren.
 * @throws Error Bei fehlender Berechtigung, Systemarchivierung oder Netzwerkfehler (über fetchWrapper).
 */
export async function archiveChat(chatId: string, archive: boolean) {
    await fetchWrapper("/api/Chat/" + chatId + "/archive",
        {
            method: "PATCH",
            body: JSON.stringify({ archive })
        });
}

/**
 * Fügt ausgewählte Benutzer über die API zu einem bestehenden Gruppenchat hinzu.
 * @param chatId ID des Ziel-Gruppenchats.
 * @param usersToAdd Liste der hinzuzufügenden Benutzer.
 * @returns Die neu hinzugefügten Gruppenmitglieder inklusive Rollen- und Klassendaten.
 * @throws Error Bei fehlgeschlagener Anfrage, fehlenden Rechten oder Netzwerkfehler (über fetchWrapper).
 */
export async function addUsers(chatId: string, usersToAdd: UserOnChatCreate[]) { // Nach Auth keine creatorId mehr
    return await fetchWrapper(`/api/Chat/${chatId}/add`, {
        method: "POST",
        body: JSON.stringify({ userIds: usersToAdd.map(u => u.userId) })
    });
}

/**
 * Befördert ein Gruppenmitglied über die API zum Gruppen-Admin.
 * @param chatId ID des Gruppenchats.
 * @param userId ID des zu befördernden Mitglieds.
 * @throws Error Bei fehlender Berechtigung, Archivierung oder Netzwerkfehler (über fetchWrapper).
 */
export async function promoteUser(chatId: string, userId: string) {
    await fetchWrapper(`/api/Chat/${chatId}/promote/${userId}`, {
        method: "PATCH"
    });
}

/**
 * Entzieht einem Gruppen-Admin über die API die Admin-Rechte im Chat.
 * @param chatId ID des Gruppenchats.
 * @param userId ID des zu degradierenden Mitglieds.
 * @throws Error Bei fehlender Berechtigung, Archivierung oder Netzwerkfehler (über fetchWrapper).
 */
export async function demoteUser(chatId: string, userId: string) {
    await fetchWrapper(`/api/Chat/${chatId}/demote/${userId}`, {
        method: "PATCH"
    });
}

/**
 * Entfernt ein Mitglied über die API aus einem Gruppenchat.
 * @param chatId ID des Gruppenchats.
 * @param userId ID des zu entfernenden Mitglieds.
 * @throws Error Bei fehlender Berechtigung, Archivierung oder Netzwerkfehler (über fetchWrapper).
 */
export async function removeUser(chatId: string, userId: string) {
    await fetchWrapper(`/api/Chat/${chatId}/remove/${userId}`, {
        method: "DELETE"
    });
}

/**
 * Lässt den angemeldeten Benutzer über die API einen Gruppenchat verlassen.
 * @param chatId ID des zu verlassenden Gruppenchats.
 * @throws Error Bei nicht erlaubtem Chat-Typ, Systemarchivierung oder Netzwerkfehler (über fetchWrapper).
 */
export async function leaveChat(chatId: string) {
    await fetchWrapper(`/api/Chat/${chatId}/leave`, {
        method: "DELETE"
    });
}

/**
 * Löscht einen Gruppenchat dauerhaft über die API.
 * @param chatId ID des zu löschenden Gruppenchats.
 * @throws Error Bei fehlender Admin-Berechtigung, Archivierung oder Netzwerkfehler (über fetchWrapper).
 */
export async function deleteChat(chatId: string) {
    await fetchWrapper(`/api/Chat/${chatId}/delete`, {
        method: "DELETE"
    });
}

/**
 * Lädt eine Datei per FormData als Anhang für einen Chat hoch.
 * @param chatId ID des Ziel-Chats.
 * @param file Ausgewählte Datei vom Client.
 * @returns Metadaten des hochgeladenen Dateianhangs.
 * @throws Error Bei zu großer bzw. leerer Datei, fehlendem Zugriff oder Netzwerkfehler (über fetchWrapper).
 */
export async function uploadFile(chatId: string, file: File): Promise<MessageAttachment> {
    const formData = new FormData();

    formData.append("file", file);

    return await fetchWrapper(`/api/Chat/${chatId}/upload`, {
        method: "POST",
        body: formData
    });
}

/**
 * Lädt einen Dateianhang eines Chats als Blob zum Speichern herunter.
 * @param chatId ID des zugehörigen Chats.
 * @param attachmentId ID des herunterzuladenden Anhangs.
 * @returns Die heruntergeladene Datei als Blob.
 * @throws Error Bei fehlendem Zugriff, nicht gefundener Datei oder Netzwerkfehler (über fetchWrapper).
 */
export async function downloadFile(chatId: string, attachmentId: string): Promise<Blob> {
    return await fetchWrapper(
        `/api/Chat/${chatId}/attachments/${attachmentId}?download=true`,
        { method: "GET" },
        true
    );
}