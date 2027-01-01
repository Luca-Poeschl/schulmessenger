import { useEffect, useRef, useState } from "react";
import ConfirmInterface from "../components/ConfirmInterface";
import "../styles/AdminPage.css";
import type { AdminStats } from "../types/adminStats";
import type { ConfirmAction } from "../types/confirmAction";
import { formatFileSize } from "../helpers/formatFileSize";
import { deleteInactiveUsers, deleteOrphanedAttachments, getAdminStats, getInactiveUsers, getOrphanedAttachments, syncClassGroups } from "../api/adminApi";
import type { User } from "../types/user";
import type { MessageAttachment } from "../types/messageAttachment";
import type { AdminClassGroupSyncResult } from "../types/adminClassGroupSyncResult";

/**
 * Admin-Dashboard mit Systemstatistiken sowie Bereinigungs- und Synchronisationsfunktionen.
 * @returns Gerendertes Admin-Dashboard.
 */
function AdminPage() {
    const [stats, setStats] = useState<AdminStats>({
        messagesToday: 0,
        messagesTotal: 0,
        usersTotal: 0,
        orphanedFiles: 0,
        orphanedFilesSize: 0,
        inactiveUsers: 0
    });

    const [actionToConfirm, setActionToConfirm] = useState<ConfirmAction | null>(null);
    const [attachmentResult, setAttachmentResult] = useState<string | null>(null);
    const [userCleanupResult, setUserCleanupResult] = useState<string | null>(null);
    const [classSyncResult, setClassSyncResult] = useState<string | null>(null);

    const attachmentFooterRef = useRef<HTMLDivElement>(null);
    const userCleanupFooterRef = useRef<HTMLDivElement>(null);
    const classSyncFooterRef = useRef<HTMLDivElement>(null);

    useEffect(() => {
        if ((!attachmentResult && !userCleanupResult && !classSyncResult) || actionToConfirm != null)
            return;

        function handlePointerDown(event: PointerEvent) {
            const target = event.target as Node;

            if (attachmentFooterRef.current && !attachmentFooterRef.current.contains(target))
                setAttachmentResult(null);

            if (userCleanupFooterRef.current && !userCleanupFooterRef.current.contains(target))
                setUserCleanupResult(null);

            if (classSyncFooterRef.current && !classSyncFooterRef.current.contains(target))
                setClassSyncResult(null);
        }

        document.addEventListener("pointerdown", handlePointerDown);

        return () => document.removeEventListener("pointerdown", handlePointerDown);
    }, [attachmentResult, userCleanupResult, classSyncResult, actionToConfirm]);

    useEffect(() => {
        loadData();
    }, [])

    /**
     * Lädt die aktuellen Dashboard-Statistiken aus dem Backend.
     */
    async function loadData() {
        const result = await getAdminStats()
        setStats(result);
    }

    /**
     * Lädt verwaiste Dateianhänge und öffnet den Bestätigungsdialog zum Löschen.
     */
    async function handleDeleteOrphanedAttachmentsButtonClick() {
        const attachmentsToDelete: MessageAttachment[] = await getOrphanedAttachments();
        setActionToConfirm({
            type: "DeleteOrphanedAttachments", attachments: attachmentsToDelete
        });
    }

    /**
     * Lädt inaktive LDAP-Benutzer und öffnet den Bestätigungsdialog zur Bereinigung.
     */
    async function handleCleanupUsersButtonClick() {
        const usersToDelete: User[] = await getInactiveUsers();
        setActionToConfirm({ type: "CleanupUsers", users: usersToDelete });
    }

    /**
     * Führt die bestätigte Admin-Löschaktion aus und aktualisiert anschließend die Statistiken.
     */
    async function handleConfirm() {
        if (!actionToConfirm) return;

        switch (actionToConfirm.type) {
            case "DeleteOrphanedAttachments": {
                const countDeletedAttachments = await deleteOrphanedAttachments();
                setAttachmentResult(`${countDeletedAttachments} tote ${countDeletedAttachments === 1 ? "Datei" : "Dateien"} gelöscht.`);
                await loadData();
                break;
            }
            case "CleanupUsers": {
                const countDeletedUsers = await deleteInactiveUsers();
                setUserCleanupResult(`${countDeletedUsers} Benutzer gelöscht.`);
                await loadData();
                break;
            }
        }

        setActionToConfirm(null);
    }

    /**
     * Stößt die manuelle KlaTapp-Synchronisation an und zeigt erstellte bzw. archivierte Klassen an.
     */
    async function handleSyncClassGroupsButtonClick() {
        const result: AdminClassGroupSyncResult = await syncClassGroups();

        if (result.createdClasses.length === 0 && result.archivedClassGroups.length === 0 && result.createdClassGroups.length === 0) {
            setClassSyncResult('Keine neuen Klassengruppen oder Klassen erstellt.')
            return;
        }

        let syncResult = "";

        if (result.createdClassGroups.length > 0 || result.archivedClassGroups.length > 0) {
            syncResult += "Klassengruppen: \n"

            result.createdClassGroups.forEach(classGroup => {
                syncResult += `${classGroup.name} wurde erstellt \n`
            });

            result.archivedClassGroups.forEach(classGroup => {
                syncResult += `${classGroup.name} wurde archiviert \n`
            });
        }

        if (result.createdClasses.length > 0) {
            syncResult += "\nKlassen: \n";

            result.createdClasses.forEach(classObj => {
                syncResult += `${classObj.className} wurde erstellt \n`
            });
        }

        setClassSyncResult(syncResult);
        await loadData();
    }

    return (
        <>
            {actionToConfirm != null && <ConfirmInterface action={actionToConfirm} onConfirm={() => handleConfirm()} onCancel={() => setActionToConfirm(null)} />}
            <div className="adminPageArea">
                <div className="adminLayout">
                    <div className="adminHeaderBar">
                        <div>
                            <h1 className="adminTitle">Admin-Dashboard</h1>
                        </div>

                        <button className="adminRefreshButton" type="button" onClick={loadData}>
                            Aktualisieren
                        </button>
                    </div>

                    <div className="adminStatsGrid">
                        <div className="adminStatCard">
                            <p className="adminStatLabel">Nachrichten heute</p>
                            <p className="adminStatValue">{stats.messagesToday}</p>
                        </div>

                        <div className="adminStatCard">
                            <p className="adminStatLabel">Nachrichten gesamt</p>
                            <p className="adminStatValue">{stats.messagesTotal}</p>
                        </div>

                        <div className="adminStatCard">
                            <p className="adminStatLabel">Benutzer gesamt</p>
                            <p className="adminStatValue">{stats.usersTotal}</p>
                        </div>

                        <div className={`adminStatCard ${stats.orphanedFiles > 0 ? "hasWarning" : ""}`}>
                            <p className="adminStatLabel">Tote Dateien</p>
                            <p className="adminStatValue">{stats.orphanedFiles}</p>
                            <p className="adminStatSubtext">{formatFileSize(stats.orphanedFilesSize)}</p>
                        </div>

                        <div className={`adminStatCard ${(stats.inactiveUsers ?? 0) > 0 ? "hasWarning" : ""}`}>
                            <p className="adminStatLabel">Inaktive User</p>
                            <p className="adminStatValue">{stats.inactiveUsers ?? '-'}</p>
                            {stats.inactiveUsers == null &&
                                <p className="adminStatSubtext">LDAP nicht erreichbar.</p>
                            }
                        </div>
                    </div>

                    <h2 className="adminSectionTitle">Wartung</h2>

                    <div className="adminActionsGrid">
                        <div className="adminActionCard">
                            <div>
                                <h3>Tote Dateien löschen</h3>
                                <p>Entfernt hochgeladene Anhänge aus der Datenbank, die keiner Nachricht mehr zugeordnet sind.</p>
                                <p className="adminActionInfo">
                                    Aktuell: {stats.orphanedFiles} {stats.orphanedFiles === 1 ? "Datei" : "Dateien"} ({formatFileSize(stats.orphanedFilesSize)})
                                </p>
                            </div>

                            <div ref={attachmentFooterRef} className="adminActionFooter">
                                <button disabled={stats.orphanedFiles === 0} className="adminDeleteButton" type="button" onClick={handleDeleteOrphanedAttachmentsButtonClick}>
                                    Tote Dateien löschen
                                </button>
                                <p className={`adminActionResult ${attachmentResult ? "visible" : ""}`}>{attachmentResult}</p>
                            </div>
                        </div>

                        <div className="adminActionCard">
                            <div>
                                <h3>Inaktive User löschen</h3>
                                <p>Gleicht alle Benutzer mit den aktiven LDAP-Konten ab und entfernt nicht mehr vorhandene User.</p>
                                <p className="adminActionInfo">
                                    Aktuell: {stats.inactiveUsers ?? "-"} Benutzer
                                </p>
                            </div>

                            <div ref={userCleanupFooterRef} className="adminActionFooter">
                                <button disabled={(stats.inactiveUsers ?? 0) === 0} className="adminDeleteButton" type="button" onClick={handleCleanupUsersButtonClick}>
                                    Inaktive User löschen
                                </button>
                                <p className={`adminActionResult ${userCleanupResult ? "visible" : ""}`}>{userCleanupResult}</p>
                            </div>
                        </div>

                        <div className="adminActionCard">
                            <div>
                                <h3>Klassengruppen synchronisieren</h3>
                                <p>Gleicht alle Klassen mit KlaTab ab, erstellt fehlende Klassengruppen und archiviert die des letzten Schuljahres.</p>
                            </div>

                            <div ref={classSyncFooterRef} className="adminActionFooter">
                                <button className="adminPrimaryButton" type="button" onClick={handleSyncClassGroupsButtonClick}>
                                    Klassengruppen synchronisieren
                                </button>
                                <p className={`adminActionResult ${classSyncResult ? "visible" : ""}`}>{classSyncResult}</p>
                            </div>
                        </div>
                    </div>
                </div>
            </div>
        </>
    );
}

export default AdminPage;