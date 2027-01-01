import ChatPage from "./pages/ChatPage";
import Header from "./components/Header";
import { isSignalRConnected, reconnectNow, startConnection, stopConnection } from "./services/signalrService";
import './styles/App.css';
import type { User } from "./types/user";
import { useEffect, useState } from "react";
import GlobalErrorBanner from "./banners/GlobalErrorBanner";
import { BrowserRouter, Navigate, Route, Routes } from "react-router-dom";
import LoginPage from "./pages/LoginPage";
import { logout } from "./api/authApi";
import { refreshTokens } from "./api/fetchWrapper";
import AdminPage from "./pages/AdminPage";
import ConnectionStatusBanner from "./banners/ConnectionStatusBanner";
import "./styles/DarkMode.css";

/**
 * Wurzelkomponente der Anwendung mit Routing, SignalR-Verbindungssteuerung, Online-Listener und Token-Refresh.
 * @returns Gerenderte Anwendungsstruktur inklusive Routing und globalen Bannern.
 */
function App() {
  const [currentUser, setCurrentUser] = useState<User | null>(() => {
    const user = localStorage.getItem("user");
    return user ? JSON.parse(user) : null;
  });

  useEffect(() => {
    if (currentUser?.role === "Student" || currentUser?.role === "Employee")
      startConnection();
  }, [currentUser]);

  useEffect(() => {
    function onAuthExpired() {
      setCurrentUser(null);
      stopConnection();
    }

    window.addEventListener("auth-expired", onAuthExpired);

    return () => window.removeEventListener("auth-expired", onAuthExpired);
  }, []);

  useEffect(() => {
    if (currentUser?.role !== "Student" && currentUser?.role !== "Employee") return;

    function handleOnline() {
      if (isSignalRConnected()) {
        window.dispatchEvent(new CustomEvent("signalr-status", { detail: "connected" }))
      } else {
        reconnectNow();
      }
    }

    window.addEventListener("online", handleOnline);

    return () => window.removeEventListener("online", handleOnline);
  }, [currentUser]);

  useEffect(() => {
    if (!currentUser) return;

    const apiUrl = import.meta.env.VITE_API_URL;

    const interval = setInterval(async () => {
      await refreshTokens(apiUrl);
    }, 10 * 60 * 1000);

    return () => clearInterval(interval);
  }, [currentUser]);

  /**
   * Setzt den lokalen Benutzerstatus zurück und meldet den Benutzer am Server ab.
   */
  async function handleLogout() {
    setCurrentUser(null);
    await logout();
  }

  return (
    <BrowserRouter>
      <GlobalErrorBanner />
      {(currentUser?.role === "Student" || currentUser?.role === "Employee") && <ConnectionStatusBanner />}
      <Header currentUser={currentUser} onLogout={handleLogout} />
      <Routes>
        <Route path="/" element={currentUser ? currentUser.role === "Administrator" ? <Navigate to="/admin" replace />
          : <Navigate to="/chats" replace /> : <LoginPage onSetCurrentUser={(user: User) => setCurrentUser(user)} />} />

        <Route path="/chats" element={currentUser?.role === "Student" || currentUser?.role === "Employee" ? <ChatPage currentUser={currentUser} />
          : <Navigate to="/" replace />} />

        <Route path="/admin" element={currentUser?.role === "Administrator" ? <AdminPage />
          : <Navigate to="/" replace />} />

        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </BrowserRouter>
  );
}

export default App;