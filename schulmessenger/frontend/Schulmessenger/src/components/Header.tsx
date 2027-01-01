import { useEffect, useState } from "react";
import { NavLink } from "react-router-dom";
import logo from "../assets/logo.png";
import "../styles/Header.css";
import type { User } from "../types/user";

/**
 * Navigationsleiste am oberen Rand mit Benutzerinfo, Rollenbadge, Darkmode-Umschalter, Navigation und Logout-Link.
 * @param props Angemeldeter Benutzer (oder null) und Logout-Callback.
 * @returns Gerenderte Header-Kopfzeile.
 */
function Header({ currentUser, onLogout }: { currentUser: User | null, onLogout: () => void; }) {
    const [isDarkMode, setIsDarkMode] = useState<boolean>(() => localStorage.getItem("theme") === "dark");

    useEffect(() => {
        document.documentElement.dataset.theme = isDarkMode ? "dark" : "light";
        localStorage.setItem("theme", isDarkMode ? "dark" : "light");
    }, [isDarkMode]);

    return (
        <header className="headerWrapper">
            <div className="headerBrand">
                <div className="headerLogoWrapper">
                    <img src={logo} alt="Schulmessenger Logo" className="headerLogo" />
                </div>
                <h4>Schulmessenger</h4>
            </div>

            {currentUser && <p>Angemeldet als: {currentUser.firstName} {currentUser.lastName}
                {currentUser.className &&
                    <span className="userClassBadge">{currentUser.className ? currentUser.className : ""}</span>}
                {currentUser.role === "Employee" &&
                    <span className="userEmployeeBadge">{"Mitarbeiter"}</span>}
                {currentUser.role === "Administrator" &&
                    <span className="userAdministratorBadge">{"Administrator"}</span>}
            </p>
            }

            <nav className="pageButtons">
                <button
                    type="button"
                    className="themeToggleButton"
                    onClick={() => setIsDarkMode(prev => !prev)}
                >
                    {isDarkMode ? (
                        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                            <circle cx="12" cy="12" r="4" />
                            <path d="M12 2v2" />
                            <path d="M12 20v2" />
                            <path d="m4.93 4.93 1.41 1.41" />
                            <path d="m17.66 17.66 1.41 1.41" />
                            <path d="M2 12h2" />
                            <path d="M20 12h2" />
                            <path d="m6.34 17.66-1.41 1.41" />
                            <path d="m19.07 4.93-1.41 1.41" />
                        </svg>
                    ) : (
                        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                            <path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z" />
                        </svg>
                    )}
                </button>

                {(currentUser?.role === "Student" || currentUser?.role === "Employee") && <NavLink
                    to="/chats" className={({ isActive }) => `navBtn ${isActive ? "active" : ""} ${currentUser?.role !== "Student" && currentUser?.role !== "Employee" ? "disabled" : ""}`}>
                    Chats
                </NavLink>}

                {currentUser?.role === "Administrator" && <NavLink
                    to="/admin" className={({ isActive }) => `navBtn ${isActive ? "active" : ""} ${currentUser?.role !== "Administrator" ? "disabled" : ""}`}>
                    Admin
                </NavLink>}

                {!currentUser && <NavLink
                    to="/" className={({ isActive }) => (isActive ? "navBtn active" : "navBtn")}>
                    Login
                </NavLink>}

                {currentUser && <NavLink
                    to="/" className={({ isActive }) => (isActive ? "navBtn active" : "navBtn")} onClick={() => onLogout()}>
                    Logout
                </NavLink>}
            </nav>
        </header>
    );
}

export default Header;