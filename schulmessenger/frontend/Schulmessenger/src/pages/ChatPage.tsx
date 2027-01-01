import { useState, useEffect, useRef } from 'react';
import { getSignalRConnection, isSignalRConnected, joinChat, leaveChat, sendMessage } from '../services/signalrService.ts';
import ChatSidebar from "../components/ChatSidebar.tsx";
import ChatInterface from "../components/ChatInterface.tsx";
import "../styles/ChatPage.css";
import type { User } from "../types/user";
import type { Chat } from "../types/chat";
import type { Message } from '../types/message.ts';
import type { UserInChatInfoMemberList } from "../types/userInChatInfoMemberList";
import { sortChatMembers } from '../helpers/sortChatMembers.ts';
import { archiveChat, getChats, getChatUsers } from '../api/chatApi.ts';
import { getMessages } from '../api/messageApi.ts';
import { getPendingMessages, getPendingsAsMessages, removePendingMessage } from '../helpers/handlePendingMessages.ts';

/**
 * Hauptseite für Schüler und Mitarbeiter mit Chat-Übersicht, Live-SignalR-Events und Offline-Warteschlange.
 * @param props Props mit dem aktuell angemeldeten Benutzer (currentUser).
 * @returns Gerenderte Chat-Ansicht mit Seitenleiste und Nachrichtenbereich.
 */
function ChatPage({ currentUser }: { currentUser: User; }) {

    const [selectedChatId, setSelectedChatId] = useState<string | null>(null);
    const [chatMembers, setChatMembers] = useState<UserInChatInfoMemberList[]>([]);
    const [chats, setChats] = useState<Chat[]>([]);
    const [messages, setMessages] = useState<Message[]>([]);

    const selectedChatIdRef = useRef<string | null>(null);
    const isFlushingRef = useRef<boolean>(false);

    const selectedChat = chats.find(c => c.chatId === selectedChatId) ?? null;

    useEffect(() => {
        selectedChatIdRef.current = selectedChatId;
    }, [selectedChatId]);

    useEffect(() => {
        getChats()
            .then(data => setChats(data))
            .catch(() => { })
    }, []);

    useEffect(() => {
        if (selectedChat?.chatId) {
            getChatUsers(selectedChat.chatId)
                .then(data => setChatMembers(data))
                .catch(() => setChatMembers([]));
        }
    }, [selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveNewChat = async (incomingNewChat: Chat, creatorId: string) => {
            await joinChat(incomingNewChat.chatId);

            setChats(prevChats => [incomingNewChat, ...prevChats]);

            if (currentUser.userId === creatorId)
                setSelectedChatId(incomingNewChat.chatId);
        };

        connection.on("ReceiveNewChat", handleReceiveNewChat);

        return () => {
            connection.off("ReceiveNewChat", handleReceiveNewChat);
        };
    }, [currentUser.userId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveUserLeftChat = async (chatId: string, userId: string) => {
            if (userId === currentUser.userId) {
                await leaveChat(chatId);

                setChats((prev) => prev.filter(c => c.chatId !== chatId));

                if (selectedChat?.chatId === chatId)
                    setSelectedChatId(null);

                return;
            }

            if (selectedChat?.chatId !== chatId)
                return;

            setChatMembers((prev) => prev.filter(m => m.userId !== userId));
        };

        connection.on("ReceiveUserLeftChat", handleReceiveUserLeftChat);
        connection.on("ReceiveUserRemovedFromChat", handleReceiveUserLeftChat);

        return () => {
            connection.off("ReceiveUserLeftChat", handleReceiveUserLeftChat);
            connection.off("ReceiveUserRemovedFromChat", handleReceiveUserLeftChat);
        };

    }, [selectedChat?.chatId, currentUser.userId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveChatDeleted = (chatId: string) => {
            if (selectedChat?.chatId === chatId)
                setSelectedChatId(null);

            setChats((prev) => prev.filter(c => c.chatId !== chatId));
        };

        connection.on("ReceiveChatDeleted", handleReceiveChatDeleted);

        return () => {
            connection.off("ReceiveChatDeleted", handleReceiveChatDeleted);
        };

    }, [selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveUserPromoted = (chatId: string, userId: string) => {
            if (selectedChat?.chatId !== chatId)
                return;

            setChatMembers((prev) => prev.map(m => {
                if (m.userId === userId)
                    return { ...m, isAdmin: true };

                return m;
            }));
        };

        connection.on("ReceiveUserPromoted", handleReceiveUserPromoted);

        return () => {
            connection.off("ReceiveUserPromoted", handleReceiveUserPromoted);
        };

    }, [selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveUserDemoted = (chatId: string, userId: string) => {
            if (selectedChat?.chatId !== chatId)
                return;

            setChatMembers((prev) => prev.map(m => {
                if (m.userId === userId)
                    return { ...m, isAdmin: false };

                return m;
            }));
        };

        connection.on("ReceiveUserDemoted", handleReceiveUserDemoted);

        return () => {
            connection.off("ReceiveUserDemoted", handleReceiveUserDemoted);
        };

    }, [selectedChat?.chatId]);

    useEffect(() => {
        if (selectedChat?.chatId) {
            const pendingsAsMessages = getPendingsAsMessages(currentUser, selectedChat.chatId);
            getMessages(selectedChat.chatId)
                .then(data => setMessages([...data, ...pendingsAsMessages]))
                .catch(() => {
                    setMessages(pendingsAsMessages);
                })
        }
    }, [selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveMessage = (incomingMessage: Message) => {
            if (incomingMessage.tempId) {
                removePendingMessage(currentUser.userId, incomingMessage.tempId)
            }

            if (incomingMessage.chatId === selectedChat?.chatId) {
                setMessages(prev => {
                    if (incomingMessage.tempId) {
                        const isOwnPending = (prev.some(m => m.tempId === incomingMessage.tempId));

                        if (isOwnPending) {
                            if (prev.some(m => m.messageId === incomingMessage.messageId)) {
                                return prev.filter(m => m.tempId !== incomingMessage.tempId);
                            }
                            return prev.map(m => m.tempId === incomingMessage.tempId ? { ...incomingMessage, tempId: null } : m);
                        }
                    }

                    if (prev.some(m => m.messageId === incomingMessage.messageId)) {
                        return prev;
                    }

                    return [...prev, { ...incomingMessage, tempId: null }];
                });
            }

            setChats(prevChats => {
                const chat = prevChats.find(c => c.chatId === incomingMessage.chatId);

                if (!chat) return prevChats;

                const previewContent = incomingMessage.content === ""
                    && incomingMessage.attachments
                    && incomingMessage.attachments.length > 0 ?
                    `${incomingMessage.attachments.length} ${incomingMessage.attachments.length === 1 ? "Anhang" : "Anhänge"}` : incomingMessage.content;


                const updatedChat = {
                    ...chat,
                    lastMessageId: incomingMessage.messageId,
                    lastMessageContent: previewContent,
                    lastMessageSenderName: incomingMessage.senderName,
                    lastMessageSentAt: incomingMessage.sentAt
                };

                return [updatedChat, ...prevChats.filter(c => c.chatId != chat.chatId)];
            }
            );
        };

        connection.on("ReceiveMessage", handleReceiveMessage);

        return () => {
            connection.off("ReceiveMessage", handleReceiveMessage);
            // Schließen der WebSocket-Verbindung wenn die Komponente gelöscht wird
        };
    }, [selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveDeletedMessage = (deletedMessage: Message) => {
            if (deletedMessage.chatId === selectedChat?.chatId) {
                setMessages(prev => prev.map((m) => m.messageId === deletedMessage.messageId ? deletedMessage : m));
            }

            setChats(prev =>
                prev.map(c => c.lastMessageId === deletedMessage.messageId ?
                    {
                        ...c,
                        lastMessageContent: deletedMessage.content,
                        lastMessageSenderName: deletedMessage.senderName
                    } : c));
        };

        connection.on("ReceiveDeletedMessage", handleReceiveDeletedMessage);

        return () => connection.off("ReceiveDeletedMessage", handleReceiveDeletedMessage);
    }, [selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleReceiveUserAdded = (chatId: string, userToAdd: UserInChatInfoMemberList) => {
            if (chatId === selectedChat?.chatId)
                setChatMembers(prev => sortChatMembers([...prev, userToAdd], currentUser.userId));
        };

        connection.on("ReceiveUserAdded", handleReceiveUserAdded);

        return () => connection.off("ReceiveUserAdded", handleReceiveUserAdded);
    }, [currentUser.userId, selectedChat?.chatId]);

    useEffect(() => {
        const connection = getSignalRConnection();

        const handleChatSystemArchived = (chatId: string) => {
            setChats(prev => prev.map(c => c.chatId === chatId ? { ...c, isSystemArchived: true, isArchived: false } : c));
        }

        connection.on("ChatSystemArchived", handleChatSystemArchived);

        return () => {
            connection.off("ChatSystemArchived", handleChatSystemArchived);
        }
    }, [])

    useEffect(() => {
        /**
         * Lädt Chats sowie den aktuellen Nachrichten- und Mitgliederstand nach Verbindungsaufbau neu.
         */
        function reloadChatData() {
            getChats()
                .then(data => setChats(data))
                .catch(() => { });

            const activeChatId = selectedChatIdRef.current;
            if (activeChatId) {
                getMessages(activeChatId)
                    .then(data => {
                        if (selectedChatIdRef.current === activeChatId) {
                            const pendingsAsMessages = getPendingsAsMessages(currentUser, activeChatId);
                            setMessages([...data, ...pendingsAsMessages]);
                        }
                    })
                    .catch(() => { });

                getChatUsers(activeChatId)
                    .then(data => {
                        if (selectedChatIdRef.current === activeChatId) {
                            setChatMembers(data);
                        }
                    })
                    .catch(() => { });
            }
        }

        /**
         * Reagiert auf SignalR-Statuswechsel und versendet zwischengespeicherte Offline-Nachrichten einmalig nach.
         * @param event Ausgelöstes signalr-status-Event mit neuem Verbindungszustand.
         */
        async function receiveSignalrStatus(event: Event) {

            const status = (event as CustomEvent<string>).detail;
            if (status === "connected") {
                if (isFlushingRef.current) return;
                isFlushingRef.current = true;

                try {
                    const pending = getPendingMessages(currentUser.userId);

                    for (const message of pending) {
                        try {
                            await sendMessage(message.chatId, message.content, message.tempId);
                            removePendingMessage(currentUser.userId, message.tempId);
                        }
                        catch {
                            if (!isSignalRConnected()) break;

                            removePendingMessage(currentUser.userId, message.tempId);
                            window.dispatchEvent(new CustomEvent("app-error", { detail: "Fehler beim Senden der gespeicherten Nachrichten!" }))
                        }
                    }

                    reloadChatData();
                }
                finally {
                    isFlushingRef.current = false;
                }
            }
        }

        function handleOnline() {
            if (!isSignalRConnected()) {
                reloadChatData();
            }
        }

        window.addEventListener("signalr-status", receiveSignalrStatus);
        window.addEventListener("online", handleOnline);

        return () => {
            window.removeEventListener("signalr-status", receiveSignalrStatus);
            window.removeEventListener("online", handleOnline);
        };
    }, [])

    /**
     * Wechselt den aktiven Chat und leert zuvor alte Nachrichten und Mitgliederlisten.
     * @param chat Ausgewählter Chat aus der Seitenleiste.
     */
    function handleSelectChat(chat: Chat) {
        if (selectedChat?.chatId === chat.chatId) return;

        setSelectedChatId(chat.chatId);
        setMessages([]);
        setChatMembers([]);
    }

    /**
     * Fügt eine neu gesendete Nachricht sofort lokal hinzu und schiebt den Chat in der Liste nach oben.
     * @param messageSent Gerade abgeschickte bzw. zwischengespeicherte Nachricht.
     */
    function handleMessageSent(messageSent: Message) {
        if (messageSent.chatId !== selectedChat?.chatId)
            return;

        setMessages(prev => [...prev, messageSent]);

        const previewContent = messageSent.content === ""
            && messageSent.attachments
            && messageSent.attachments.length > 0 ?
            `${messageSent.attachments.length} ${messageSent.attachments.length === 1 ? "Anhang" : "Anhänge"}` : messageSent.content;

        setChats(prevChats => {
            const chat = prevChats.find(c => c.chatId === messageSent.chatId);

            if (!chat) return prevChats;

            return [{
                ...chat, lastMessageId: messageSent.messageId, lastMessageContent: previewContent,
                lastMessageSenderName: messageSent.senderName, lastMessageSentAt: messageSent.sentAt
            },
            ...prevChats.filter(c => c.chatId != chat.chatId)];
        });
    }

    /**
     * Markiert eine gelöschte Nachricht im Zustand als entfernt und aktualisiert bei Bedarf die Chat-Vorschau.
     * @param messageId ID der gelöschten Nachricht.
     */
    function handleMessageDeleted(messageId: string) {
        setMessages(prev => prev.map(
            (m) => m.messageId === messageId
                ? { ...m, isDeleted: true, content: "Diese Nachricht wurde gelöscht.", attachments: [] } : m)
        );

        if (messages.length > 0 && messages[messages.length - 1].messageId == messageId) {
            setChats(prev => prev.map((c) => {
                if (c.chatId !== selectedChat?.chatId) return c;

                return { ...c, lastMessageContent: "Diese Nachricht wurde gelöscht." };
            }
            ));
        }
    }

    /**
     * Aktualisiert das lokale Archivierungs-Flag eines Chats.
     * @param chatId ID des betroffenen Chats.
     * @param archive Neuer Archivierungsstatus.
     */
    function onChatArchived(chatId: string, archive: boolean) {
        setChats(prev => prev.map(c => {
            if (c.chatId === chatId) {
                return { ...c, isArchived: archive }
            } return c
        }))
    }

    /**
     * Speichert den neuen Archivierungsstatus am Server und übernimmt ihn lokal.
     * @param chatId ID des betroffenen Chats.
     * @param archive True zum Archivieren, false zum Entarchivieren.
     */
    async function handleArchiveChat(chatId: string, archive: boolean) {
        await archiveChat(chatId, archive);
        onChatArchived(chatId, archive);
    }

    return (
        <>
            <div className='chatPageArea'>
                <div className='chatSidebarArea'>
                    <ChatSidebar currentUser={currentUser} chats={chats} selectedChat={selectedChat} onSelectChat={(chat: Chat) => handleSelectChat(chat)} onChatArchived={handleArchiveChat} />
                </div>
                <div className='chatInterfaceArea'>
                    <ChatInterface currentUser={currentUser} chatMembers={chatMembers} messages={messages} onMemberRemoved={((user: UserInChatInfoMemberList) => setChatMembers(prev => prev.filter(m => m.userId !== user.userId)))}
                        onMemberPromoted={(user: UserInChatInfoMemberList) => setChatMembers(prev => prev.map(m => { if (m.userId === user.userId) { return { ...m, isAdmin: true }; } return m; }))}
                        onMemberDemoted={(user: UserInChatInfoMemberList) => setChatMembers(prev => prev.map(m => { if (m.userId === user.userId) { return { ...m, isAdmin: false }; } return m; }))}
                        selectedChat={selectedChat} onRemoveChatById={(chatId: string) => { if (chatId === selectedChat?.chatId) { setSelectedChatId(null); } setChats(prev => prev.filter(c => c.chatId !== chatId)); }}
                        onMessageSent={(messageSent: Message) => handleMessageSent(messageSent)}
                        onAddUsers={(usersToAdd: UserInChatInfoMemberList[]) => { setChatMembers(prev => sortChatMembers([...prev, ...usersToAdd], currentUser.userId)); }}
                        onMessageDeleted={handleMessageDeleted} onChatArchived={handleArchiveChat}
                        onBack={() => setSelectedChatId(null)} />
                </div>
            </div>
        </>
    );
}

export default ChatPage;