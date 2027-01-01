import type { Class } from "../types/class";
import { fetchWrapper } from "./fetchWrapper";

/**
 * Ruft alle verfügbaren Schulklassen für die Benutzersuche über die API ab.
 * @returns Liste aller Schulklassen.
 * @throws Error Bei abgelaufener Session, Server- oder Netzwerkfehler (über fetchWrapper).
 */
export async function getClasses(): Promise<Class[]> {
    return await fetchWrapper("/api/Class");
}