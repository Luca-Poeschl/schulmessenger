import { useState } from "react";
import "../styles/ChatSidebar.css";
import type { Chat } from "../types/chat";
import type { ChatCreate } from "../types/chatCreate";
import type { User } from "../types/user";
import CreateChat from "./CreateChat";
import { ChatList } from "./ChatList";

/**
 * Linke Seitenleiste mit Neuer-Chat-Button, aktiven Chats und einklappbaren archivierten Chats.
 * @param props Benutzer, alle Chats, aktiver Chat sowie Auswahl- und Archivierungs-Callbacks.
 * @returns Gerenderte Chat-Seitenleiste.
 */
function ChatSidebar({ currentUser, chats, selectedChat, onSelectChat, onChatArchived }: { currentUser: User, chats: Chat[], selectedChat: Chat | null, onSelectChat: (chat: Chat) => void; onChatArchived: (chatId: string, archive: boolean) => void }) {

    const [openChatMenuId, setOpenChatMenuId] = useState<string | null>(null);
    const [showArchivedChats, setShowArchivedChats] = useState<boolean>(false);

    const archivedChats: Chat[] = chats.filter(c => c.isSystemArchived || c.isArchived);
    const activeChats: Chat[] = chats.filter(c => !c.isSystemArchived && !c.isArchived)

    /**
     * Schließt das geöffnete Drei-Punkte-Menü in der Chat-Liste.
     */
    function handleCloseMenu() {
        setOpenChatMenuId(null);
    }

    /**
     * Öffnet einen bereits existierenden Direktchat direkt, statt ihn doppelt anzulegen.
     * @param chat Daten des neu angefragten Chats.
     * @returns True, wenn ein bestehender Direktchat gefunden und geöffnet wurde, sonst false.
     */
    function handleChatCreated(chat: ChatCreate): boolean {
        if (chat.chatType === "Groupchat") return false;

        const existingChat = chats.find(c => c.chatType == "Direct" && c.otherUserId === chat.users[0]?.userId);
        if (existingChat) {
            onSelectChat(existingChat);
            return true;
        }

        return false;
    }

    /**
     * Öffnet oder schließt das Kontextmenü für den angegebenen Chat.
     * @param chatId ID des Chats, dessen Menü umgeschaltet wird.
     */
    function handleToggleMenu(chatId: string) {
        setOpenChatMenuId(prev => prev === chatId ? null : chatId);
    }

    /**
     * Schaltet den Archivierungsstatus eines Chats um und schließt anschließend das Menü.
     * @param chat Betroffenes Chat-Objekt.
     */
    function handleToggleArchive(chat: Chat) {
        onChatArchived(chat.chatId, !chat.isArchived);
        handleCloseMenu();
    }

    return (
        <aside className="chatSidebarWrapper">
            <CreateChat currentUser={currentUser} onChatCreated={(chat: ChatCreate) => handleChatCreated(chat)} />
            <div className="chatSidebarScrollArea">
                {archivedChats.length > 0 && (
                    <>
                        <button
                            type="button"
                            className="archivedToggleButton"
                            onClick={() => setShowArchivedChats(prev => !prev)}
                        >
                            Archivierte Chats ({archivedChats.length}) {showArchivedChats ? "▲" : "▼"}
                        </button>

                        {showArchivedChats && (
                            <ul className="archivedChatList">
                                <ChatList
                                    chats={archivedChats}
                                    selectedChat={selectedChat}
                                    openChatMenuId={openChatMenuId}
                                    onSelectChat={onSelectChat}
                                    onToggleMenu={handleToggleMenu}
                                    onCloseMenu={handleCloseMenu}
                                    onToggleArchive={handleToggleArchive}
                                />
                            </ul>
                        )}
                    </>
                )}

                <ul className="chatList">
                    <ChatList
                        chats={activeChats}
                        selectedChat={selectedChat}
                        openChatMenuId={openChatMenuId}
                        onSelectChat={onSelectChat}
                        onToggleMenu={handleToggleMenu}
                        onCloseMenu={handleCloseMenu}
                        onToggleArchive={handleToggleArchive}
                    />
                </ul>
            </div>
        </aside>
    );
}

export default ChatSidebar;