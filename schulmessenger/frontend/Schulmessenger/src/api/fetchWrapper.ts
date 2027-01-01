import { getSignalRConnection } from "../services/signalrService";

let refreshPromise: Promise<boolean> | null = null; // Damit überall gewartet wird, bis die Tokens refreshed sind und nicht doppelt angefragt wird

/**
 * Erneuert die Session-Cookies über den Refresh-Endpunkt und bündelt parallele Anfragen.
 * @param apiUrl Basis-URL des Backends.
 * @returns True bei erfolgreichem Token-Refresh, sonst false.
 */
export async function refreshTokens(apiUrl: string): Promise<boolean> {
  if (!refreshPromise) {
    refreshPromise = (async () => {
      try {
        const result = await fetch(apiUrl + "/api/Auth/refresh", {
          method: "POST",
          credentials: "include"
        });

        return result.ok;
      } catch {
        return false;
      } finally {
        refreshPromise = null;
      }
    })();
  }
  return refreshPromise;
}

/**
 * Bereinigt lokale Benutzerdaten nach Ablauf der Session und benachrichtigt die App.
 * @param sessionMessage Anzuzeigender Fehlertext für das globale Banner.
 */
function handleSessionExpired(sessionMessage: string) {
  localStorage.removeItem("user");

  window.dispatchEvent(new CustomEvent("auth-expired"));

  window.dispatchEvent(
    new CustomEvent("app-error", { detail: sessionMessage }),
  );
}

/**
 * Zentraler API-Wrapper mit Cookies, SignalR-Connection-ID, automatischem Token-Refresh und Fehlerbanner-Auslösung.
 * @param endpoint Relativer API-Pfad ab Basis-URL.
 * @param options Optionale Fetch-Konfiguration (Methode, Body, Header).
 * @param asBlob Gibt an, ob die Antwort statt JSON als Blob gelesen werden soll.
 * @returns Gelesene JSON-Antwort, Blob bei asBlob oder null bei HTTP 204.
 * @throws Error Bei abgelaufener Session, HTTP-Fehlerstatus oder Netzwerkfehler („Server nicht erreichbar.“).
 */
export async function fetchWrapper(
  endpoint: string,
  options: RequestInit = {},
  asBlob: boolean = false
) {
  try {
    const apiUrl = import.meta.env.VITE_API_URL;
    const headers = new Headers(options.headers);

    const connection = getSignalRConnection();
    if (connection?.connectionId)
      headers.set("X-Connection-Id", connection.connectionId);

    if (!headers.has("Content-Type") && !(options.body instanceof FormData))
      headers.set("Content-Type", "application/json");

    const config: RequestInit = {
      ...options,
      headers,
      credentials: "include"
    };

    let res = await fetch(apiUrl + endpoint, config);

    if (res.status === 401 && !endpoint.includes("/api/Auth/login") && !endpoint.includes("/api/Auth/revoke")) {
      const sessionMessage = "Ungültige Session. Bitte erneut anmelden.";
      const refreshSuccess = await refreshTokens(apiUrl);

      if (refreshSuccess) {
        res = await fetch(apiUrl + endpoint, config);
      } else {
        handleSessionExpired(sessionMessage);
        throw new Error(sessionMessage);
      }
    }

    if (!res.ok) {
      let errorMessage = `Fehler: ${res.status}`;

      try {
        const data = await res.json();
        errorMessage = data.detail || data.title || errorMessage;
      } catch {
        //
      }

      window.dispatchEvent(
        new CustomEvent("app-error", { detail: errorMessage }),
      );
      throw new Error(errorMessage);
    }

    if (res.status === 204) return null;

    if (asBlob) return await res.blob();

    return await res.json();
  } catch (err: unknown) {
    if (err instanceof TypeError) {
      const networkMsg = "Server nicht erreichbar.";
      window.dispatchEvent(
        new CustomEvent("app-error", { detail: networkMsg }),
      );
      throw new Error(networkMsg, { cause: err });
    }
    throw err;
  }
}