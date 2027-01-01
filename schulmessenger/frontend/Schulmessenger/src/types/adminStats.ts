export interface AdminStats {
    messagesToday: number,
    messagesTotal: number,
    usersTotal: number,
    orphanedFiles: number,
    orphanedFilesSize: number,
    inactiveUsers?: number | null
}