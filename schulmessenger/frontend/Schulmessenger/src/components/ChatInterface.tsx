import { Fragment, useLayoutEffect, useRef, useState } from "react";
import { deleteMessage } from "../api/messageApi";
import { formatMessageDate } from "../helpers/formatMessageDate";
import { formatMessageTime } from "../helpers/formatMessageTime";
import { isSignalRConnected, sendMessage } from "../services/signalrService";
import "../styles/ChatInterface.css";
import type { Chat } from "../types/chat";
import type { Message } from "../types/message";
import type { User } from "../types/user";
import type { UserInChatInfoMemberList } from "../types/userInChatInfoMemberList";
import ChatInfo from "./ChatInfo";
import MessageInput from "./MessageInput";
import MessageMenuInterface from "./MessageMenuInterface";
import type { FileUpload } from "../types/fileUpload";
import type { MessageAttachment } from "../types/messageAttachment";
import { downloadFile, uploadFile } from "../api/chatApi";
import { formatFileSize } from "../helpers/formatFileSize";
import { refreshTokens } from "../api/fetchWrapper";
import { addPendingMessage } from "../helpers/handlePendingMessages";

/**
 * Chat-Ansicht mit Nachrichtenverlauf, Dateianhängen, Löschmenü und Eingabebereich.
 * @param props Aktiver Chat, Nachrichten, Mitglieder sowie Callbacks für Senden, Löschen, Archivieren und Mitgliederverwaltung.
 * @returns Gerenderte Chat-Oberfläche oder Platzhalter ohne ausgewählten Chat.
 */
function ChatInterface({ currentUser, selectedChat, chatMembers, messages, onMemberRemoved, onMemberDemoted, onMemberPromoted, onRemoveChatById, onMessageSent, onAddUsers, onMessageDeleted, onChatArchived, onBack }:
    {
        currentUser: User; selectedChat: Chat | null; chatMembers: UserInChatInfoMemberList[]; messages: Message[]; onMemberRemoved: (user: UserInChatInfoMemberList) => void;
        onMemberPromoted: (user: UserInChatInfoMemberList) => void; onMemberDemoted: (user: UserInChatInfoMemberList) => void; onRemoveChatById: (chatId: string) => void; onMessageSent: (messageSent: Message) => void;
        onAddUsers: (usersToAdd: UserInChatInfoMemberList[]) => void; onMessageDeleted: (messageId: string) => void; onChatArchived: (chatid: string, archive: boolean) => void;
        onBack: () => void;
    }) {

    const [activeMessageMenuId, setActiveMessageMenuId] = useState<string | null>(null);

    const messageListRef = useRef<HTMLUListElement>(null);

    const currentUserIsAdmin = chatMembers.some(
        member => member.userId === currentUser.userId && member.isAdmin
    );

    /**
     * Scrollt die Nachrichtenliste automatisch bis zum neuesten Eintrag nach unten.
     */
    function scrollToBottom() {
        if (!messageListRef.current) return;
        messageListRef.current.scrollTop = messageListRef.current.scrollHeight; // Ganz nach unten
    }

    useLayoutEffect(() => { // useLayoutEffect statt useEffect => wird vorm Zeichnen im Browser ausgeführt
        scrollToBottom();
    }, [messages, selectedChat?.chatId, selectedChat?.isArchived]);

    /**
     * Lädt bei aktiver Verbindung Anhänge hoch, sendet per SignalR oder speichert reine Offline-Texte lokal.
     * @param content Getrimmter Nachrichtentext.
     * @param files Liste ausgewählter Dateianhänge.
     */
    async function handleSendButtonClicked(content: string, files: FileUpload[]) {
        if (!selectedChat) return;

        if (files.length > 0 && !isSignalRConnected()) {
            window.dispatchEvent(new CustomEvent("app-error", { detail: "Dateien können nur bei aktiver Verbindung gesendet werden." }))
            return;
        }

        // const tempId = crypto.randomUUID(); // RandomId auf dem Client => wird nachher bei ReceiveMessage mit der richtigen Id ausgetauscht
        const tempId = "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (char) => {
            const random = (Math.random() * 16) | 0;
            const value = char === "x" ? random : (random & 0x3) | 0x8;
            return value.toString(16);
        }); // Temporär bis auf HTTPS umgestellt wird!

        const sentAt = new Date().toISOString();
        try {
            let uploadedAttachments: MessageAttachment[] = [];
            if (files.length > 0) {
                uploadedAttachments = await Promise.all(
                    files.map((file) => uploadFile(selectedChat.chatId, file.file))
                );
            }
            const attachmentIds = uploadedAttachments.map(a => a.attachmentId);

            const messageSent: Message = {
                chatId: selectedChat!.chatId,
                messageId: tempId,
                content: content,
                senderId: currentUser.userId,
                senderName: `${currentUser.firstName} ${currentUser.lastName}`,
                sentAt,
                isSystemMessage: false,
                isDeleted: false,
                tempId: tempId,
                attachments: uploadedAttachments,
                isPending: true
            };

            onMessageSent(messageSent);

            if (!isSignalRConnected()) {
                addPendingMessage(currentUser.userId, { tempId, chatId: selectedChat.chatId, content, sentAt: messageSent.sentAt });
            }
            else {
                await sendMessage(selectedChat!.chatId, content, tempId, attachmentIds);
            }
        }
        catch (err) {
            if (files.length === 0) {
                addPendingMessage(currentUser.userId, { tempId, chatId: selectedChat.chatId, content, sentAt })
            }
            console.error("Fehler beim Hochladen oder Versenden:", err); // FetchWrapper??
        }
    }

    /**
     * Löscht eine Nachricht über die API und schließt das Kontextmenü.
     * @param messageId ID der zu löschenden Nachricht.
     */
    async function handleDeleteMessage(messageId: string) {
        try {
            await deleteMessage(messageId);

            onMessageDeleted(messageId);

            setActiveMessageMenuId(null);
        }
        catch {
            // Wird in fetchWrapper gehandelt // Für weitere optionale Ausgabe der Fehlermeldung
        }
    }

    /**
     * Lädt einen Dateianhang als Blob herunter und stößt den Browser-Download an.
     * @param attachmentId ID des Anhangs.
     * @param fileName Vorgeschlagener Dateiname beim Speichern.
     */
    async function handleDownloadFile(attachmentId: string, fileName: string) {
        if (!selectedChat) return;

        try {
            const blob = await downloadFile(selectedChat.chatId, attachmentId);
            const blobUrl = window.URL.createObjectURL(blob);

            const link = document.createElement("a");
            link.href = blobUrl;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();
            link.remove();

            window.URL.revokeObjectURL(blobUrl);
        } catch {
            // Wird in fetchWrapper gehandelt
        }
    }

    /**
     * Erneuert bei Bedarf die Auth-Cookies und öffnet ein Bild in einem neuen Tab.
     * @param fileUrl Vollständige API-URL zum Bildanhang.
     */
    async function handleOpenImage(fileUrl: string) {
        await refreshTokens(import.meta.env.VITE_API_URL);
        window.open(fileUrl, "_blank");
    }

    return (
        <div className="chatInterfaceWrapper">
            {selectedChat ?
                <>
                    <ChatInfo currentUser={currentUser} currentUserIsAdmin={currentUserIsAdmin} selectedChat={selectedChat} chatMembers={chatMembers} onMemberRemoved={onMemberRemoved}
                        onMemberPromoted={(user: UserInChatInfoMemberList) => onMemberPromoted(user)}
                        onMemberDemoted={(user: UserInChatInfoMemberList) => onMemberDemoted(user)}
                        onRemoveChatById={(chatId: string) => onRemoveChatById(chatId)}
                        onAddUsers={(usersToAdd: UserInChatInfoMemberList[]) => onAddUsers(usersToAdd)}
                        onBack={onBack} />

                    <ul key={`${selectedChat.chatId}-messageList`} ref={messageListRef} className="messageList">
                        {
                            messages.map((message, index) => {
                                const messageDate = new Date(message.sentAt);
                                const prevMessageDate = new Date(messages[index - 1]?.sentAt);
                                const showNewDayBanner = messageDate.toDateString() !== prevMessageDate.toDateString();

                                return (
                                    <Fragment key={message.tempId ?? message.messageId}> {/* Übergreifendes Element braucht einen Key => Fragment gewährleistet das, ohne ein neues Element einzufügen => da in ul nur li rein sollten */}
                                        {showNewDayBanner ? <li className="newDayBanner">{formatMessageDate(messageDate)}</li> : ""}

                                        <li className={`messageElement ${message.senderId === currentUser.userId ? "own" : ""} ${message.isSystemMessage ? "systemMessage" : ""}`}>
                                            {message.messageId === activeMessageMenuId && !selectedChat.isSystemArchived && !selectedChat.isArchived && <MessageMenuInterface onClose={() => setActiveMessageMenuId(null)} onDelete={() => handleDeleteMessage(message.messageId)} />}
                                            <div className="messageFirstLineWrapper">
                                                <div className="messageSenderName" hidden={message.senderId === currentUser.userId || message.isDeleted || !message.senderName}>{message.senderName}</div>
                                                {!message.isSystemMessage && !message.isDeleted && !selectedChat.isSystemArchived && !selectedChat.isArchived && (selectedChat.chatType !== "Direct" && currentUserIsAdmin || message.senderId === currentUser.userId) && !message.tempId
                                                    && <button className="messageMenuButton" type="button" onClick={() => setActiveMessageMenuId(message.messageId)}>⋮</button>}
                                            </div>

                                            {message.attachments && message.attachments.length > 0 && (
                                                <div className="messageAttachmentsWrapper">
                                                    {message.attachments.map((file) => {
                                                        const fileUrl = `${import.meta.env.VITE_API_URL}/api/Chat/${selectedChat?.chatId}/attachments/${file.attachmentId}`;
                                                        const isImage = file.contentType.startsWith("image/");

                                                        return isImage ? (
                                                            <div key={file.attachmentId} className="attachmentImageWrapper">
                                                                <img src={fileUrl} alt={file.fileName} className="attachmentImage"
                                                                    onClick={() => handleOpenImage(fileUrl)}
                                                                    onLoad={scrollToBottom} />
                                                            </div>
                                                        ) : (
                                                            <div key={file.attachmentId} className="attachmentDocumentCard">
                                                                <div className="documentIcon">📄</div>
                                                                <div className="documentMeta">
                                                                    <span className="documentName">{file.fileName}</span>
                                                                    <span className="documentSize">{formatFileSize(file.fileSize)}</span>
                                                                </div>


                                                                <button type="button" className="documentDownloadButton"
                                                                    onClick={() => handleDownloadFile(file.attachmentId, file.fileName)}>
                                                                    <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round">
                                                                        <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" />
                                                                        <polyline points="7 10 12 15 17 10" />
                                                                        <line x1="12" y1="15" x2="12" y2="3" />
                                                                    </svg>
                                                                </button>
                                                            </div>
                                                        );
                                                    })}
                                                </div>
                                            )}

                                            {message.content && message.content !== "" && <div className="messageContent">{message.content}</div>}
                                            <div className="messageSentAt">{message.tempId ? "✓" : "✓✓"} {formatMessageTime(message.sentAt)}</div>
                                        </li>
                                    </Fragment>
                                );
                            }
                            )
                        }
                    </ul>

                    <div className="chatFooterArea">
                        {selectedChat.isSystemArchived ?
                            <div className="chatArchivedBanner">
                                <span>
                                    Diese Klassengruppe wurde zum Schuljahresende archiviert. Du kannst hier keine Nachrichten mehr senden.
                                </span>
                            </div>
                            : selectedChat.isArchived ?
                                <div className="chatArchivedBanner">
                                    <span>Dieser Chat ist archiviert.</span>
                                    <button type="button" onClick={() => onChatArchived(selectedChat.chatId, false)}>
                                        Entarchivieren
                                    </button>
                                </div>
                                :
                                <MessageInput key={selectedChat.chatId} onSendMessage={(content: string, files: FileUpload[]) => handleSendButtonClicked(content, files)} />
                        }
                    </div>
                </>
                : <p>Chat auswählen</p>
            }
        </div >
    );
}

export default ChatInterface;