import { useEffect, useRef, useState } from "react";
import "../styles/ConnectionStatusBanner.css";

/**
 * Zeigt Verbindungs- und Offline-Hinweise für SignalR sowie Internetstatus auf Deutsch an.
 * @returns Statusbanner-Element oder null, wenn kein Verbindungsproblem vorliegt.
 */
function ConnectionStatusBanner() {
    const [signalrStatus, setSignalrStatus] = useState<string | null>(null);

    const wasOfflineRef = useRef(false);

    const statusMessages: Record<string, string> = {
        connected: "Verbunden",
        reconnecting: "Verbindung wird wiederhergestellt...",
        offline: "Keine Internetverbindung",
        disconnected: "Verbindung getrennt",
    };

    useEffect(() => {
        function handleStatusEvent(event: Event) {
            const status = (event as CustomEvent<string>).detail;

            if (status === "connected") {
                if (!wasOfflineRef.current) return;
                wasOfflineRef.current = false;
                setSignalrStatus(status);
                return;
            }

            wasOfflineRef.current = true;
            setSignalrStatus(status);
        }

        function handleOffline() {
            wasOfflineRef.current = true;
            setSignalrStatus("offline");
        }

        window.addEventListener("signalr-status", handleStatusEvent);
        window.addEventListener("offline", handleOffline);

        return () => {
            window.removeEventListener("signalr-status", handleStatusEvent);
            window.removeEventListener("offline", handleOffline);
        };
    }, []);

    useEffect(() => {
        if (!signalrStatus)
            return;

        if (signalrStatus === "connected") {
            const timer = setTimeout(() => {
                setSignalrStatus(null);
            }, 5000);

            return () => clearTimeout(timer);
        }
    }, [signalrStatus]);

    if (!signalrStatus) return null;

    return (
        <div className="connectionStatusBanner">
            <div className={`statusContent ${signalrStatus}`}>
                <p>{statusMessages[signalrStatus] ?? signalrStatus}</p>
            </div>
            <button type="button" onClick={() => setSignalrStatus(null)}>✕</button>
        </div>
    );
}

export default ConnectionStatusBanner;