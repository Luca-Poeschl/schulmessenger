# Schulmessenger

Eine webbasierte, schulinterne Echtzeit-Messenger-Anwendung für die Kommunikation zwischen Schülern und Lehrkräften. Der **Schulmessenger** ersetzt lange E-Mail-Ketten und datenschutzbedenkliche Privat-Messenger im Schulalltag durch eine eigene Plattform mit **Active-Directory-/LDAP-Anmeldung**, automatischer **Klassengruppen-Synchronisation** über KlaTab und Datenhaltung im schulinternen **Microsoft SQL Server**, plattformunabhängig im Browser und ohne private Telefonnummern.

**Inhalt:** [Funktionen](#funktionen) · [Architektur und Tech-Stack](#architektur-und-tech-stack) · [Einrichtung und lokaler Start](#einrichtung-und-lokaler-start) · [Einblicke in die Anwendung](#einblicke-in-die-anwendung)

<p align="center">
  <img src="./doku/bilder/chat_uebersicht.png" width="720" alt="Schulmessenger Chat-Übersicht">
</p>

---

## Funktionen

| Bereich | Funktionsumfang |
| --- | --- |
| **Authentifizierung & Rollen** | Anmeldung über das schuleigene Active Directory via LDAP mit automatischer Rollenzuweisung (`Student`, `Employee`, `Administrator`). Sitzung per JWT und Refresh-Token-Rotation in `HttpOnly`-Cookies (7 Tage Gültigkeit). |
| **Echtzeit-Kommunikation** | Direkt- und Gruppenchats über SignalR (WebSockets) mit Tagesbannern, Systemmeldungen, Benutzersuche inkl. Klassenfilter, persönlicher Chat-Archivierung und Löschen eigener Nachrichten. |
| **Automatische Klassengruppen** | Abgleich mit der KlaTab-Schnittstelle beim Serverstart sowie täglich um 04:00 Uhr. Schüler werden beim Login automatisch ihrer aktuellen Klasse zugeordnet. Alte Klassengruppen werden zum Schuljahreswechsel archiviert. |
| **Dateianhänge & Offline-Queue** | Textnachrichten bis 4.000 Zeichen sowie bis zu 10 Dateien bzw. Bilder (max. 10 MB pro Datei). Bei Verbindungsabbruch werden Textnachrichten im `localStorage` zwischengespeichert und nach dem Reconnect automatisch versendet. |
| **Gruppenverwaltung & Schutz** | Gruppen-Administratoren verwalten Mitglieder (hinzufügen, entfernen, befördern, degradieren) und können Nachrichten oder ganze Gruppen löschen. Schüler können bei der Gruppenerstellung keine Lehrkräfte hinzufügen. |
| **UI/UX & Dark Mode** | Vertrautes Zwei-Spalten-Messenger-Layout, umschaltbarer Light-/Dark-Mode im Header sowie responsives Design mit Zurück-Navigation für Smartphones. |
| **Admin-Dashboard** | Systemstatistiken (Nachrichten heute/gesamt, Benutzer), Bereinigung verwaister Dateianhänge und ausgetretener LDAP-Konten (mit Bestätigungsdialog) sowie manuelle KlaTab-Synchronisation. |

---

## Architektur und Tech-Stack

### Systemüberblick

```mermaid
flowchart LR
    FE["React + TypeScript Frontend"]
    API["ASP.NET Core Backend"]
    DB[("MS SQL Server")]
    AD["Active Directory"]
    KT["KlaTab-Service"]

    FE -->|"REST-API"| API
    FE <-->|"SignalR / WebSockets"| API
    API --> DB
    API --> AD
    API --> KT
```

### Eingesetzte Technologien

| Schicht | Technologien & Pakete |
| --- | --- |
| **Backend** | `.NET 10`, **ASP.NET Core Web API**, **SignalR**, **Entity Framework Core** `10.0.12` + `SqlServer`, `System.DirectoryServices.Protocols` `10.0.12`, `JwtBearer` `10.0.12`, `System.IdentityModel.Tokens.Jwt` `8.23.0`, `DotNetEnv` `3.2.0`, `Microsoft.AspNetCore.OpenApi` `10.0.12`, `Scalar.AspNetCore` `2.17.6` |
| **Frontend** | **React** `19.2.8`, **TypeScript** `6.0.2`, **Vite** `8.3.0`, `react-router-dom` `7.18.4`, `@microsoft/signalr` `10.0.11`, **ESLint** `10.10.0`, CSS |
| **Tests** | **xUnit** `2.9.3`, **Moq** `4.21.0`, `Microsoft.EntityFrameworkCore.Sqlite` `10.0.14` |
| **Schulinfrastruktur** | Microsoft SQL Server, Active Directory, KlaTab-Service |

### Projektstruktur

```text
schulmessenger/
├── backend/Schulmessenger/
│   ├── Schulmessenger.Domain/              # Entitäten & Enums (User, Chat, Message, ...)
│   ├── Schulmessenger.Application/         # Interfaces, DTOs, Services, Helpers & Extensions
│   ├── Schulmessenger.Persistence.MSSQL/   # DbContext, Konfigurationen & Migrationen
│   ├── Schulmessenger.Api/                 # Program.cs, Controller, SignalR-Hub & BackgroundServices
│   └── Schulmessenger.Tests/               # Automatisierte xUnit-Tests
└── frontend/Schulmessenger/src/            # React + TypeScript Frontend (api, banners, components, helpers, pages, services, styles, types)
```

---

## Einrichtung und lokaler Start

### Voraussetzungen

* `.NET 10 SDK` (z. B. mit JetBrains Rider)
* `Node.js` inklusive `npm` (z. B. mit Visual Studio Code)
* Microsoft SQL Server
* Active Directory und KlaTab-Service

### 1. Repository klonen

```bash
git clone {https-url}
```

### 2. Backend konfigurieren & starten

1. Die Solution `schulmessenger/backend/Schulmessenger/Schulmessenger.sln` öffnen.
2. Im Verzeichnis `schulmessenger/backend/Schulmessenger/Schulmessenger.Api/` die Vorlage `.env.example` als `.env` speichern und die Platzhalter ersetzen.

<details>
<summary>Alle benötigten Umgebungsvariablen im Backend (<code>.env</code>)</summary>

| Bereich | Variablen |
| --- | --- |
| **Datenbank & CORS** | `CONNECTION_STRING`, `FRONTEND_ADDRESS` |
| **Active Directory / LDAP** | `LDAP_HOST`, `LDAP_PORT`, `LDAP_DOMAIN`, `LDAP_BASE_DN`, `LDAP_STUDENT_PATH`, `LDAP_EMPLOYEE_PATH` |
| **JWT-Signatur** | `JWT_SECRET` |
| **Test- & Admin-Konten** | `TEST_EMPLOYEE_GUID`, `TEST_EMPLOYEE_USERNAME`, `TEST_EMPLOYEE_PASSWORD`, `ADMIN_GUID`, `ADMIN_USERNAME`, `ADMIN_PASSWORD` |
| **KlaTab & Zeitzone** | `KLATAPP_BASE_ADDRESS`, `KLATAPP_ADDRESS`, `LOCAL_TIMEZONE_INFO` |

</details>

3. Datenbankmigrationen im Ordner `schulmessenger/backend/Schulmessenger/` ausführen:

   ```bash
   dotnet ef database update --project Schulmessenger.Persistence.MSSQL --startup-project Schulmessenger.Api
   ```

4. Das Backend über `Program.cs` bzw. das `http`-Profil starten (`http://0.0.0.0:5066`). Im Development-Modus steht die interaktive API-Dokumentation unter `http://<DEINE-IP>:5066/scalar/v1` bereit.

> **Lokale Entwicklung:** Im Development-Modus stellt `DevLdapService` zusätzlich das konfigurierte Test-Lehrer-Konto (`TEST_EMPLOYEE_*`) bereit.

### 3. Frontend konfigurieren & starten

1. In `schulmessenger/frontend/Schulmessenger/` die Datei `.env.example` als `.env` speichern und die Platzhalter ersetzen.
2. Abhängigkeiten installieren und den Entwicklungsserver starten:

   ```bash
   npm install
   npm run dev
   ```

### 4. Tests ausführen

Im Ordner `schulmessenger/backend/Schulmessenger/` die Backend-Testsuite ausführen:

```bash
dotnet test
```

---

## Einblicke in die Anwendung

### Anmeldung

Schüler, Lehrkräfte und Administratoren melden sich zentral mit ihren schulinternen Zugangsdaten an und werden rollenbasiert auf die Chat-Ansicht oder das Admin-Dashboard weitergeleitet.

<img src="./doku/bilder/login.png" width="720" alt="Login-Maske des Schulmessengers">

### Dateianhänge im Chatverlauf

Bis zu 10 Dateien oder Bilder (max. 10 MB pro Datei) können gemeinsam versendet werden. Bilder erscheinen als Vorschau im Verlauf, Dokumente als kompakte Karte mit Dateigröße und Download-Button.

<img src="./doku/bilder/chat_anhaenge.png" width="720" alt="Chatverlauf mit Bildvorschau und Dokumentanhang">

### Chats erstellen & Gruppen verwalten

Direkt- und Gruppenchats entstehen über eine filterbare Benutzersuche (Name & Schulklasse). Gruppen-Admins können Teilnehmer jederzeit hinzufügen, befördern, degradieren oder entfernen sowie Gruppen löschen.

| Neuen Gruppenchat anlegen | Gruppenverwaltung & Mitglieder |
| :---: | :---: |
| <img src="./doku/bilder/chat_erstellen.png" width="430" alt="Modal zum Erstellen eines neuen Gruppenchats"> | <img src="./doku/bilder/gruppe_verwalten.png" width="430" alt="Gruppenverwaltung mit Mitgliederliste und Admin-Aktionen"> |

### Archivierung & Offline-Warteschlange

Über das Drei-Punkte-Menü (`⋮`) an einem Chat in der Seitenleiste lassen sich Chats persönlich archivieren und jederzeit wieder entarchivieren. Zum Schuljahreswechsel archivierte Klassengruppen bleiben im Bereich **Archivierte Chats** weiter lesbar. Verliert das Endgerät die Verbindung, informiert das Statusbanner oben, während neu verfasste Textnachrichten lokal zwischengespeichert (`✓`) und beim Reconnect automatisch versendet (`✓✓`) werden.

<img src="./doku/bilder/chat_archiviert.png" width="720" alt="Archivierte Chats, Drei-Punkte-Menü und schreibgeschützte Klassengruppe">

<img src="./doku/bilder/chat_offline.png" width="720" alt="Verbindungsbanner und lokal zwischengespeicherte Offline-Nachricht">

### Dark Mode & Mobile Ansicht

Das Farbschema lässt sich jederzeit im Header umschalten. Auf schmalen Bildschirmen wechselt die Ansicht automatisch zwischen Chat-Übersicht und geöffnetem Chat.

| Desktop (Dark Mode) | Smartphone (Responsive) |
| :---: | :---: |
| <img src="./doku/bilder/chat_darkmode.png" width="432" height="270" alt="Schulmessenger im Dark Mode"> | <img src="./doku/bilder/chat_mobile.png" width="125" height="270" alt="Responsive Ansicht auf dem Smartphone"> |

### Administrator-Dashboard & Wartung

Auf `/admin` stehen Systemkennzahlen sowie Wartungsfunktionen für verwaiste Dateianhänge, nicht mehr im LDAP vorhandene Konten und den manuellen KlaTab-Abgleich bereit. Kritische Löschaktionen werden vorab über einen Bestätigungsdialog mit betroffenen Einträgen abgesichert.

<img src="./doku/bilder/admin_dashboard.png" width="720" alt="Admin-Dashboard mit Statistiken und Wartungsaktionen">

<img src="./doku/bilder/admin_bestaetigung.png" width="720" alt="Bestätigungsdialog zur Bereinigung inaktiver Benutzer">
