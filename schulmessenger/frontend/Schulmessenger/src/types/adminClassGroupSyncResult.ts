import type { ChatOnSyncResult } from "./chatOnSyncResult";
import type { Class } from "./class"

export type AdminClassGroupSyncResult = {
    createdClassGroups: ChatOnSyncResult[],
    archivedClassGroups: ChatOnSyncResult[],
    createdClasses: Class[];
}