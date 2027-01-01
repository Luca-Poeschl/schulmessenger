export type UserRole = "Student" | "Employee" | "Administrator"

export interface User{
    userId: string,
    firstName: string,
    lastName: string,
    role: UserRole,
    className: string | null
}