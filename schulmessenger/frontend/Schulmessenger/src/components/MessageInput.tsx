import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import "../styles/MessageInput.css";
import { type FileUpload } from "../types/fileUpload";
import { formatFileSize } from "../helpers/formatFileSize";

/**
 * Nachrichten-Eingabefeld mit automatischer Textfeldhöhe, Dateianhängen (max. 10 Dateien) und Vorschau.
 * @param props Callback zum Übergeben des Nachrichtentexts und ausgewählter Dateien.
 * @returns Gerendertes Eingabeformular inklusive Dateivorschau.
 */
function MessageInput({ onSendMessage }: { onSendMessage: (content: string, files: FileUpload[]) => void; }) {
    const [content, setContent] = useState<string>("");
    const [error, setError] = useState<string | null>(null);
    const [selectedFiles, setSelectedFiles] = useState<FileUpload[]>([]);
    const textAreaRef = useRef<HTMLTextAreaElement>(null);
    const fileInputRef = useRef<HTMLInputElement>(null);
    const filesRef = useRef(selectedFiles);

    useEffect(() => {
        if (!error) return;

        function handleClick() {
            setError(null);
        }

        document.addEventListener("pointerdown", handleClick);

        return () => document.removeEventListener("pointerdown", handleClick);
    }, [error]);

    useEffect(() => {
        filesRef.current = selectedFiles;
    }, [selectedFiles]);

    useEffect(() => {
        return () => {
            filesRef.current.forEach(f => {
                if (f.previewUrl) URL.revokeObjectURL(f.previewUrl);
            });
        };
    }, []);

    /**
     * Validiert Textlänge sowie Dateien, übergibt die Nachricht nach oben und leert das Eingabefeld.
     */
    function onSubmitMessage() {
        const trimmedContent = content.trim();
        if (trimmedContent === "" && selectedFiles.length === 0) {
            setError("Die Eingabe darf nicht leer sein!");
            return;
        }

        if (trimmedContent.length > 4000) {
            setError("Die Eingabe darf maximal 4000 Zeichen betragen!");
            return;
        }

        setError(null);
        onSendMessage(trimmedContent, selectedFiles);
        setContent("");
        setSelectedFiles([]);

        if (textAreaRef.current)
            textAreaRef.current.style.height = "auto";

        if (fileInputRef.current)
            fileInputRef.current.value = "";
    }

    /**
     * Sendet die Nachricht beim Drücken der Enter-Taste ohne Shift ab.
     * @param e Tastatur-Event aus der Textarea.
     */
    function handleKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
        if (e.key === "Enter" && !e.shiftKey) {
            e.preventDefault();
            onSubmitMessage();
        }
    }

    /**
     * Fängt das Absenden des Formulars ab und leitet an onSubmitMessage weiter.
     * @param e Submit-Event des Eingabeformulars.
     */
    function handleSubmit(e: React.SubmitEvent<HTMLFormElement>) {
        e.preventDefault();
        onSubmitMessage();
    }

    /**
     * Aktualisiert den Eingabetext und passt die Höhe des Textfelds dynamisch bis 120 px an.
     * @param e Change-Event des Textfelds.
     */
    function handleInput(e: React.ChangeEvent<HTMLTextAreaElement>) {
        setContent(e.target.value);
        setError(null);

        if (textAreaRef.current) {
            textAreaRef.current.style.height = "auto";
            textAreaRef.current.style.height = `${Math.min(textAreaRef.current.scrollHeight, 120)}px`;
        }
    }

    /**
     * Prüft ausgewählte Dateien auf Anzahl und 10-MB-Limit und erzeugt bei Bildern eine Vorschau-URL.
     * @param e Change-Event des File-Inputs.
     */
    function handleFileSelect(e: React.ChangeEvent<HTMLInputElement>) {
        const files = e.target.files;
        if (!files || files.length === 0) return;

        if(selectedFiles.length + files.length > 10){
            setError("Es dürfen maximal 10 Dateien gleichzeitig versendet werden!");
            return;
        }


        const newFiles: FileUpload[] = [];
        let hasOversized = false;

        for (const file of Array.from(files)) {
            if (file.size > 10 * 1024 * 1024) {
                hasOversized = true;
                continue;
            }

            // const id = crypto.randomUUID();
            const id = "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (char) => {
                const random = (Math.random() * 16) | 0;
                const value = char === "x" ? random : (random & 0x3) | 0x8;
                return value.toString(16);
            }); // Temporär bis auf HTTPS umgestellt wird!

            newFiles.push({
                id: id,
                file: file,
                previewUrl: file.type.startsWith("image/")
                    ? URL.createObjectURL(file)
                    : undefined
            });
        }

        if (hasOversized) {
            setError("Mindestens eine Datei ist größer als 10 MB und wurde übersprungen!");
        }
        else {
            setError(null);
        }

        setSelectedFiles((prev) => [...prev, ...newFiles]);

        e.target.value = "";
    }

    /**
     * Entfernt einen ausgewählten Dateianhang und gibt dessen Vorschau-URL wieder frei.
     * @param fileId Temporäre ID der zu entfernenden Datei.
     */
    function handleRemoveFile(fileId: string) {
        const file = selectedFiles.find(f => f.id === fileId);
        if (file?.previewUrl) {
            URL.revokeObjectURL(file.previewUrl);
        }
        setSelectedFiles(prev => prev.filter(f => f.id !== fileId));
    }

    return (
        <form className="messageInputWrapper" onSubmit={handleSubmit}>
            {selectedFiles.length > 0 && (
                <ul className="filePreviewList">
                    {selectedFiles.map((file) => (
                        <li key={file.id} className="filePreviewCard">
                            <button type="button" className="removeFileButton"
                                onClick={() => handleRemoveFile(file.id)}>X
                            </button>

                            <div className="filePreviewImage">
                                {file.previewUrl
                                    ? <img src={file.previewUrl} alt={file.file.name} />
                                    : <div className="documentIcon">📄</div>}
                            </div>

                            <div className="fileMeta">
                                <span className="fileName">{file.file.name}</span>
                                <span className="fileSize">{formatFileSize(file.file.size)}</span>
                            </div>
                        </li>
                    ))}
                </ul>
            )}

            {error && <p className="errorMessage">{error}</p>}
            <input ref={fileInputRef} id="chatFileInput" type="file" multiple className="fileSelectInput" onChange={handleFileSelect} />
            <label htmlFor="chatFileInput" className="fileSelectLabel" title="Datei anhängen"><svg
                xmlns="http://www.w3.org/2000/svg"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
                className="fileSelectIcon">
                <path d="m21.44 11.05-9.19 9.19a6 6 0 0 1-8.49-8.49l8.57-8.57A4 4 0 1 1 18 8.84l-8.59 8.57a2 2 0 0 1-2.83-2.83l8.49-8.48" />
            </svg>
            </label>
            <textarea rows={1} ref={textAreaRef} value={content}
                onChange={handleInput}
                onKeyDown={handleKeyDown}
                className="messageInputField" placeholder="Deine Nachricht..." ></textarea>
            <button type="submit" className="messageSendButton">Senden</button>
        </form>
    );
};

export default MessageInput;