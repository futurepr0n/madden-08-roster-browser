![Madden](Madden08.API/images/docs/logo.png)
# Madden 08 Web Editor ( & API)

This project has evolved from a C# Class Library into a full-featured **Modern Web Application** for editing Madden 08 Franchise (`.fra`) and Roster (`.ros`) files.

It provides a beautiful, user-friendly interface to manage your teams, players, coaches, and league settings, powered by a robust .NET 8 Backend.

![React](https://img.shields.io/badge/Frontend-React_18-61DAFB?logo=react)
![.NET](https://img.shields.io/badge/Backend-.NET_8.0-512BD4?logo=dotnet)
![Status](https://img.shields.io/badge/Status-Active_Development-brightgreen)

## ✨ Features

### 🏈 Roster Management
*   **Visual Depth Charts**: Drag-and-drop interface to reorder players. View offensive and defensive lineups in a clean, position-based grid.
*   **Player Editor**: Full aesthetic editor for attributes, contracts, and biographical data.
*   **Grid View**: Sortable, filterable list of all players (grouped by team or position).
*   **Free Agency**: Sign free agents or release players effortlessly.

### 🏟️ Franchise Tools
*   **Team Editor**: Rename teams, manage salary caps, and view roster depth.
*   **Coach Editor**: Hire/fire coaches and adjust their **Playbooks** (West Coast, Cover 2, etc.) and strategy sliders (Aggression, Run/Pass Split).
*   **Stadium Renovator**: Rename stadiums and manage facility details.
*   **Relocation**: Move teams to different cities with a simple dropdown.

### 📁 Advanced Tools
*   **Table Explorer**: Upload *any* Madden file (`.ros`, `.fra`, `.db`) to inspect raw database tables and records.
*   **Safe Editing**: Files are uploaded to a session sandbox (`_edit`), preserving your original files (`_orig`) from accidental corruption.

### 📅 League & Draft
*   **Draft Board**: View the upcoming draft order and trade picks between teams.
*   **Trade Center**: (Planned) Execute blockbuster player trades.

---

## 🚀 Getting Started

### Prerequisites
*   Windows 10/11 (Required for the native `tdbaccess.dll` integration)
*   .NET 8.0 SDK
*   Node.js (for Frontend)

### Running the App
We have provided a convenient "One-Click" script to launch both the Backend API and the Frontend UI.

1.  Open PowerShell in the root directory.
2.  Run:
    ```powershell
    .\start-app.ps1
    ```
3.  The browser will automatically open to `http://localhost:5173`.

### Workspaces: how editing works
Everything you edit lives in a **workspace**, a full copy of your game's data folder (`Documents\Madden NFL 08`).
Your game files are never changed directly; only **Install to Game** writes back, with backups, undo and restore.

1. **First run:** the home page finds your game (install folder from the registry, data folder in Documents). If it
   can't, type the folders in; they're checked and remembered (`%LOCALAPPDATA%\Madden08Editor\settings.json`).
2. **Start a workspace** on the home page:
   - **From my game**: copy your game data as it is.
   - **From a folder**: someone's mod folder; anything it lacks comes from your game.
   - **From a file**: one file (`.ros`, `.fra`, `GAMEDATA.dat`, `DB_TEMPLATES.dat`…) replaces your game's copy; rosters
     and franchise files ask which file they replace (or add as new). The file then opens.
3. **Disk space:** each workspace is a full copy, about 4 GB for a typical modded game (backups made by tools are
   skipped). The editor shows the size and free space first and refuses when there isn't room plus 1 GB.
4. **Workspace Files** page: where each file came from, which you edited, *Replace with…* (swap in another file;
   *Undo swap* brings the previous one back), *Reset* (copy it again from where it came from).
5. **Gamepad** page: one style (Numbers / Xbox / PlayStation / Custom) for every place the game shows gamepad buttons: text labels (`DB_TEMPLATES.dat`), play-call icons (`UIS_LIB_CONTROLLER_ICONS.dat`, copied from the install's `data1` when missing), receiver icons (`STADATA.dat`), small button glyphs and controller pictures (`UIS_LIB_COMMON.dat`, `UIS_LIB_FRONT_END.dat`). Changes stay in the workspace until Install to Game; Numbers restores the originals from the workspace's source files. Xbox art is the game's own; PlayStation art is the CC0 Kenney Input Prompts pack (`Madden08.Server/Assets/GamepadIcons/kenney`); Custom uses your PNGs (`1.png`..`12.png`, `controller.png`) saved under the workspace's `_gamepad_custom` folder.
6. **Install to Game** writes only the files you changed into the game data folder.

Older workspaces (from before full copies) still open; *Upgrade to full* on the home page moves one into the
workspaces folder and fills in what it lacks from your game.


### Building from Source

If you want to build the project manually for deployment or development:

#### Backend
```powershell
cd Madden08.Server
dotnet restore
dotnet build -c Release
```
*Note: Ensure `tdbaccess.dll` is present in the output directory.*

#### Frontend
```powershell
cd madden-08-ui
npm install
npm run build
```

---

## 🏗️ Architecture

The solution consists of three main parts:

1.  **`Madden08.API` (Core Library)**: The foundational C# library that interacts with the legacy `tdbaccess.dll` to read/write the binary file formats.
2.  **`Madden08.Server` (Backend)**: An ASP.NET Core Web API that acts as the bridge, ensuring thread-safe access to the file and exposing RESTful endpoints.
3.  **`madden-08-ui` (Frontend)**: A React + Vite Single Page Application (SPA) offering a modern, glassmorphism-inspired UI.

---

## 🤝 Credits & Origins

This project utilizes the `tdbaccess.dll` files produced by **Artem Khassanov** ([https://www.artemkh.com/nhl/](https://www.artemkh.com/nhl/)). Without his foundational work parsing ease Trivial DB file structures, modern tools like this would not be possible.

The core API wrapper was originally developed by **ozwolf-software** (`Madden08.API`), designed to provide a domain-driven approach to editing these files. This project expands on that goal by providing a complete user interface.

The **Table Explorer** feature and file upload logic are adapted from [madden-file-tools](https://github.com/bep713/madden-file-tools) by **bep713**. This integration allows for low-level exploration of tables and records, mirroring the functionality provided by their excellent Node.js library.

## 📝 Developer Guide
If you are an AI Agent or Developer looking to extend this project, please read the [AI Developer Guide](docs/AI_DEVELOPER_GUIDE.md) for critical details on Immutability, Locking, and X64 architecture requirements.