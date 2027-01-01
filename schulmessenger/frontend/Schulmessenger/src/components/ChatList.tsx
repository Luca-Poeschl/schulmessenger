import { formatMessageTime } from "../helpers/formatMessageTime";
import type { Chat } from "../types/chat";
import ChatMenuInterface from "./ChatMenuInterface";
import "../styles/ChatList.css";

/**
 * Rendert eine Liste von Chats inklusive letzter Nachrichtenvorschau und Kontextmenü.
 * @param props Chat-Einträge, aktueller Chat, Menüstatus und Auswahl-/Archiv-Callbacks.
 * @returns Liste von Chat-Elementen als Fragment.
 */
export function ChatList({
    chats, selectedChat, openChatMenuId, onSelectChat, onToggleMenu, onCloseMenu, onToggleArchive }:
    {
        chats: Chat[]; selectedChat: Chat | null; openChatMenuId: string | null; onSelectChat: (chat: Chat) => void; onToggleMenu: (chatId: string) => void; onCloseMenu: () => void; onToggleArchive: (chat: Chat) => void;
    }) {
    return (
        <>
            {chats.map(chat => (
                <li
                    key={chat.chatId}
                    className={`chatElement ${selectedChat?.chatId === chat.chatId ? "active" : ""} ${openChatMenuId === chat.chatId ? "menuOpen" : ""}`}
                    onClick={() => onSelectChat(chat)}
                >
                    <div className="chatNameArea">{chat.name}</div>
                    <div className="chatLastMessageSenderArea">
                        {chat.lastMessageSenderName !== null && chat.lastMessageSenderName !== "System"
                            ? `${chat.lastMessageSenderName}:`
                            : ""}
                    </div>
                    <div className="chatLastMessageContentArea">{chat.lastMessageContent}</div>
                    <div className="chatLastMessageSentAtArea">{formatMessageTime(chat.lastMessageSentAt)}</div>

                    {!chat.isSystemArchived && (
                        <div className="chatMenuOuterWrapper">
                            <button
                                type="button"
                                className="chatMenuButton"
                                onPointerDown={(e) => e.stopPropagation()}
                                onClick={(e) => {
                                    e.stopPropagation();
                                    onToggleMenu(chat.chatId);
                                }}
                            >
                                ⋮
                            </button>

                            {openChatMenuId === chat.chatId && (
                                <ChatMenuInterface
                                    isArchived={chat.isArchived}
                                    onToggleArchive={() => onToggleArchive(chat)}
                                    onClose={onCloseMenu}
                                />
                            )}
                        </div>
                    )}
                </li>
            ))}
        </>
    );
}