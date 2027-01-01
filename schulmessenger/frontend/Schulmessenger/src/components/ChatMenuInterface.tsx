import { useEffect, useRef } from "react";
import "../styles/ChatMenuInterface.css";

/**
 * Dropdown-Menü eines Chats zum Archivieren oder Entarchivieren mit Klick-außerhalb-Erkennung.
 * @param props Archivierungsstatus sowie Callbacks zum Umschalten und Schließen.
 * @returns Gerendertes Kontextmenü für den Chat.
 */
export function ChatMenuInterface({ isArchived, onToggleArchive, onClose }: {
    isArchived: boolean; onToggleArchive: () => void; onClose: () => void;
}) {
    const menuWrapperRef = useRef<HTMLDivElement>(null);

    useEffect(() => {
        function handlePointerDown(event: PointerEvent) {
            if (menuWrapperRef.current && !menuWrapperRef.current.contains(event.target as Node))
                onClose();
        }

        document.addEventListener("pointerdown", handlePointerDown);

        return () => document.removeEventListener("pointerdown", handlePointerDown);
    }, [onClose]);

    return (
        <div
            ref={menuWrapperRef}
            className="chatMenuWrapper"
            onClick={(e) => e.stopPropagation()}
        >
            <button
                className="chatMenuArchiveButton"
                type="button"
                onClick={onToggleArchive}
            >
                {isArchived ? "Entarchivieren" : "Archivieren"}
            </button>
        </div>
    );
}

export default ChatMenuInterface;