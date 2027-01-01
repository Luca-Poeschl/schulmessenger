import * as signalR from "@microsoft/signalr";
import { refreshTokens } from "../api/fetchWrapper";

let connection: signalR.HubConnection | null = null;
let startPromise: Promise<void> | null = null; // Damit gewartet wird, bis die Connection besteht und nicht doppelt angefragt wird
let isManualReconnect = false;

/**
 * Erstellt die zentrale SignalR-HubConnection inklusive automatischem Reconnect und Status-Events.
 * @returns Gemeinsame SignalR-HubConnection-Instanz.
 */
export function getSignalRConnection() {
  if (!connection) {
    const apiUrl = import.meta.env.VITE_API_URL;
    connection = new signalR.HubConnectionBuilder()
      .withUrl(apiUrl + "/hubs/schulmessenger", {
        withCredentials: true
      })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (ctx) =>
          ctx.previousRetryCount < 4 ? [0, 2000, 5000, 10000][ctx.previousRetryCount] : 15000
      })
      .build();

    connection.onreconnecting(() => {
      window.dispatchEvent(new CustomEvent("signalr-status", { detail: "reconnecting" }));
    });

    connection.onreconnected(() => {
      window.dispatchEvent(new CustomEvent("signalr-status", { detail: "connected" }));
    });

    connection.onclose(() => {
      if (!isManualReconnect) {
        window.dispatchEvent(new CustomEvent("signalr-status", { detail: "disconnected" }));
      }
    });
  }
  return connection;
}

/**
 * Erzwingt bei erneuter Online-Meldung einen sofortigen Wiederaufbau der SignalR-Verbindung.
 */
export async function reconnectNow() {
  if (isManualReconnect) return;

  const conn = getSignalRConnection();

  if (conn.state === signalR.HubConnectionState.Reconnecting) {
    isManualReconnect = true;

    try {
      await conn.stop();
    } catch {
      //
    } finally {
      isManualReconnect = false;
    }
  }

  await startConnection();

  if (connection && conn.state === signalR.HubConnectionState.Disconnected) {
    window.dispatchEvent(new CustomEvent("signalr-status", { detail: "reconnecting" }));
    setTimeout(() => {
      if (connection && connection.state === signalR.HubConnectionState.Disconnected) {
        reconnectNow();
      }
    }, 5000);
  }
}

/**
 * Prüft, ob sowohl das Gerät online als auch die SignalR-Verbindung aktiv verbunden ist.
 * @returns True, wenn Online-Status und SignalR-State „Connected“ erfüllt sind.
 */
export function isSignalRConnected(): boolean {
  return navigator.onLine && connection?.state === signalR.HubConnectionState.Connected;
}

/**
 * Startet die SignalR-Verbindung einmalig und versucht bei 401 zuerst einen Token-Refresh.
 * @returns Promise des laufenden Startversuchs oder undefined, wenn bereits verbunden.
 */
export async function startConnection() {
  const conn: signalR.HubConnection | null = getSignalRConnection();

  if (startPromise) return startPromise;

  if (conn.state === signalR.HubConnectionState.Disconnected) {
    startPromise = (async () => {
      try {
        await conn.start();
        window.dispatchEvent(new CustomEvent("signalr-status", { detail: "connected" }));
      } catch (err) {
        if (err instanceof Error && (err.message.includes("401") || err.message.includes("Unauthorized"))) {
          const refreshed = await refreshTokens(import.meta.env.VITE_API_URL);
          if (refreshed) {
            try {
              await conn.start();
              window.dispatchEvent(new CustomEvent("signalr-status", { detail: "connected" }));
              return;
            } catch (retryErr) {
              console.error("Fehler beim Retry", retryErr);
              return;
            }
          }
        }
        console.error("Fehler", err);
      } finally {
        startPromise = null;
      }
    })();

    return startPromise;
  }
}

/**
 * Beendet die aktuelle SignalR-Verbindung sauber (z. B. beim Logout oder Session-Ablauf).
 */
export async function stopConnection() {
  if (connection) {
    try {
      await connection.stop();
    } catch {
      //
    } finally {
      connection = null;
      startPromise = null;
      isManualReconnect = false;
    }
  }
}

/**
 * Sendet eine Chatnachricht samt optionalen Anhang-IDs über den SignalR-Hub.
 * @param chatId ID des Ziel-Chats.
 * @param content Nachrichtentext.
 * @param tempId Temporäre Client-ID zur späteren Zuordnung beim Empfang.
 * @param attachmentIds Optionale Liste hochgeladener Anhangs-IDs.
 * @throws Error Wenn keine aktive SignalR-Verbindung besteht oder der Hub einen HubException-Fehler meldet.
 */
export async function sendMessage(
  chatId: string,
  content: string,
  tempId: string,
  attachmentIds?: string[]
) {
  const conn = getSignalRConnection();

  if (conn.state !== signalR.HubConnectionState.Connected) {
    throw new Error("Keine Verbindung zum Server!");
  }

  await conn.invoke("SendMessage", chatId, content, tempId, attachmentIds);
}

/**
 * Tritt einer SignalR-Chat-Gruppe für neue Chats bei.
 * @param chatId ID des beizutretenden Chats.
 */
export async function joinChat(chatId: string) {
  const conn = getSignalRConnection();
  await startConnection();

  try {
    await conn.invoke("JoinChat", chatId);
  } catch (err) {
    console.error("Fehler beim Beitreten des Chats!", err);
  }
}

/**
 * Verlässt eine SignalR-Chat-Gruppe auf der aktuellen Verbindung.
 * @param chatId ID des zu verlassenden Chats.
 */
export async function leaveChat(chatId: string) {
  const conn = getSignalRConnection();
  if (conn.state !== signalR.HubConnectionState.Connected) return;

  try {
    await conn.invoke("LeaveChat", chatId);
  } catch (err) {
    console.error("Fehler beim Verlassen des Chats!", err);
  }
}