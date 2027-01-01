import type { Message } from "../types/message";
import type { PendingMessage } from "../types/pendingMessage";
import type { User } from "../types/user";

/**
 * Liest zwischengespeicherte Offline-Nachrichten eines Benutzers aus dem localStorage.
 * @param userId ID des angemeldeten Benutzers.
 * @returns Liste der noch nicht übertragenen Offline-Nachrichten.
 */
export function getPendingMessages(userId: string): PendingMessage[] {
    return JSON.parse(localStorage.getItem(`pendingMessages_${userId}`) ?? "[]");
}

/**
 * Fügt eine noch nicht gesendete Offline-Nachricht zur lokalen Warteschlange hinzu.
 * @param userId ID des angemeldeten Benutzers.
 * @param msg Zwischenzuspeichernde Nachricht.
 */
export function addPendingMessage(userId: string, msg: PendingMessage) {
    const existing = getPendingMessages(userId);
    existing.push(msg);
    localStorage.setItem(`pendingMessages_${userId}`, JSON.stringify(existing));
}

/**
 * Entfernt eine erfolgreich gesendete oder verworfene Nachricht anhand ihrer tempId aus dem localStorage.
 * @param userId ID des angemeldeten Benutzers.
 * @param tempId Temporäre ID der zu entfernenden Nachricht.
 */
export function removePendingMessage(userId: string, tempId: string) {
    const filtered = getPendingMessages(userId).filter(m => m.tempId !== tempId);
    localStorage.setItem(`pendingMessages_${userId}`, JSON.stringify(filtered));
}

/**
 * Wandelt gespeicherte Offline-Nachrichten eines Chats in direkt darstellbare Message-Objekte um.
 * @param user Aktueller Benutzer für Absender-ID und -Name.
 * @param chatId ID des aktuell geöffneten Chats.
 * @returns Als Pending markierte Message-Objekte für diesen Chat.
 */
export function getPendingsAsMessages(user: User, chatId: string): Message[] {
    return getPendingMessages(user.userId)
        .filter(p => p.chatId === chatId)
        .map(p => ({
            chatId: p.chatId,
            messageId: p.tempId,
            content: p.content,
            senderId: user.userId,
            senderName: `${user.firstName} ${user.lastName}`,
            sentAt: p.sentAt,
            isSystemMessage: false,
            isDeleted: false,
            tempId: p.tempId,
            attachments: [],
            isPending: true
        }));
}