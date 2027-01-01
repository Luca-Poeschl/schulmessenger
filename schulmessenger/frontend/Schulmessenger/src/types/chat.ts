export type ChatType = "Direct" | "Groupchat" | "ClassGroup"

export type ChatInfoType = "Organize" | "AddUser"

export interface Chat {
    chatId: string,
    name: string | null,
    description: string | null,
    chatType: ChatType,
    lastMessageId: string | null,
    lastMessageContent: string | null,
    lastMessageSenderName: string | null,
    lastMessageSentAt: string | null,
    isSystemArchived: boolean,
    isArchived: boolean,
    otherUserId?: string | null,
}