import { useState } from "react";
import "../styles/CreateChat.css";
import type { User } from "../types/user.ts";
import CreateChatInterface from "./CreateChatInterface.tsx";
import type { ChatCreate } from "../types/chatCreate.ts";

/**
 * Button zum Öffnen des Modals für die Erstellung eines neuen Chats.
 * @param props Aktueller Benutzer und Callback bei neu angefragtem Chat.
 * @returns Button samt optional geöffnetem Erstellungs-Modal.
 */
export function CreateChat({ currentUser, onChatCreated }: { currentUser: User; onChatCreated: (chat: ChatCreate) => boolean; }) {
    const [showCreateInterface, setShowCreateInterface] = useState<boolean>(false);

    return (
        <div className="createChatWrapper">
            <input className="createChatButton" type="button" value={"Neuer Chat"} onClick={() => setShowCreateInterface(true)} />
            {
                showCreateInterface && <CreateChatInterface currentUser={currentUser} onCancelButtonClicked={() => setShowCreateInterface(false)} 
                onChatCreated={(chat: ChatCreate) => onChatCreated(chat)} />
            }
        </div>
    );
}

export default CreateChat;