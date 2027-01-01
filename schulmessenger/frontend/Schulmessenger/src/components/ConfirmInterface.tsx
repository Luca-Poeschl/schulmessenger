import type { ConfirmAction } from "../types/confirmAction";
import { formatFileSize } from "../helpers/formatFileSize";
import '../styles/ConfirmInterface.css';

/**
 * Allgemeiner Bestätigungsdialog für kritische Gruppen- und Admin-Aktionen.
 * @param props Auszuführende Aktion samt Details sowie Bestätigungs- und Abbruch-Callbacks.
 * @returns Gerendertes Bestätigungs-Modal.
 */
export function ConfirmInterface({ action, onConfirm, onCancel }:
    { action: ConfirmAction, onConfirm: () => void, onCancel: () => void; }) {

    let confirmText = "";
    switch (action.type) {
        case "PromoteUser":
            confirmText = (`${action.user.firstName} ${action.user.lastName} wirklich befördern`);
            break;
        case "DemoteUser":
            confirmText = (`${action.user.firstName} ${action.user.lastName} wirklich degradieren`);
            break;
        case "RemoveUser":
            confirmText = (`${action.user.firstName} ${action.user.lastName} wirklich aus der Gruppe entfernen`);
            break;
        case "LeaveGroup":
            confirmText = ("die Gruppe wirklich verlassen");
            break;
        case "DeleteGroup":
            confirmText = ("die Gruppe wirklich löschen");
            break;
        case "DeleteOrphanedAttachments":
            confirmText = (`${action.attachments.length} tote ${action.attachments.length === 1 ? "Datei" : "Dateien"} (${formatFileSize(action.attachments.reduce((sum, attachment) => sum + attachment.fileSize, 0))}) wirklich löschen`);
            break;
        case "CleanupUsers":
            confirmText = action.users.length === 1
                ? "1 inaktiven Benutzer wirklich löschen"
                : `${action.users.length} inaktive Benutzer wirklich löschen`;
            break;
    }

    const isWideCard = action.type === "CleanupUsers" || action.type === "DeleteOrphanedAttachments";

    return (
        <div className="confirmBackground" onClick={() => onCancel()}>
            <div className={`confirmCard ${isWideCard ? "wide" : ""}`} onClick={(e) => e.stopPropagation()}>
                <p className="confirmMessage">Möchtest du {confirmText}?</p>

                {action.type === "CleanupUsers" && action.users.length > 0 && (
                    <ul className="confirmUserList">
                        {action.users.map(user => (
                            <li key={user.userId} className="confirmUserListItem">
                                <span className="confirmUserName">{user.firstName} {user.lastName}</span>
                                {user.className && <span className="userClassBadge">{user.className}</span>}
                                {user.role === "Employee" && <span className="userEmployeeBadge">Mitarbeiter</span>}
                            </li>
                        ))}
                    </ul>
                )}

                {action.type === "DeleteOrphanedAttachments" && action.attachments.length > 0 && (
                    <ul className="confirmUserList">
                        {action.attachments.map(attachment => (
                            <li key={attachment.attachmentId} className="confirmUserListItem">
                                <span className="confirmUserName">{attachment.fileName}</span>
                                <span className="confirmUserUsername">{formatFileSize(attachment.fileSize)}</span>
                            </li>
                        ))}
                    </ul>
                )}

                <div className="confirmButtonGroup">
                    <button className="confirmConfirmButton" type="button" onClick={() => onConfirm()}>Bestätigen</button>
                    <button className="confirmCancelButton" type="button" onClick={() => onCancel()}>Abbrechen</button>
                </div>
            </div>
        </div>
    );
}

export default ConfirmInterface;