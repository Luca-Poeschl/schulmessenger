import { stopConnection } from "../services/signalrService";
import type { LoginRequest } from "../types/loginRequest";
import type { User } from "../types/user";
import { fetchWrapper } from "./fetchWrapper";

/**
 * Sendet die Anmeldedaten an das Backend und speichert den Benutzer bei Erfolg lokal.
 * @param userOnLogin Eingegebener Benutzername und Passwort.
 * @returns Der angemeldete Benutzer oder null bei fehlgeschlagenem Login.
 */
export async function login(userOnLogin: LoginRequest) {
    try {
        const data: User = await fetchWrapper("/api/Auth/login", {
            method: "POST",
            body: JSON.stringify(userOnLogin)
        });

        if (data?.userId) {
            localStorage.setItem("user", JSON.stringify(data));
            return data;
        }
    }
    catch {
        // Fehlerbehandlung in fetchWrapper
    }

    return null;
}

/**
 * Widerruft das Refresh-Token beim Server, trennt SignalR und entfernt lokale Benutzerdaten.
 */
export async function logout() {
    try {
        await fetchWrapper("/api/Auth/revoke", {
            method: "POST"
        });
    }
    catch {
        //
    }
    finally {
        await stopConnection();
        localStorage.removeItem("user");
    }
}