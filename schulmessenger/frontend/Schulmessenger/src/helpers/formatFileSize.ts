/**
 * Formatiert eine Dateigröße in Bytes lesbar als B, KB oder MB.
 * @param bytes Dateigröße in Bytes.
 * @returns Lesbare Größenangabe mit Einheit.
 */
export function formatFileSize(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}