# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Full-stack Madden 08 editor for Franchise (`.fra`) and Roster (`.ros`) files. Three-tier architecture:

- **Madden08.API** (C# .NET 8.0): Core library with immutable domain records, wraps native `tdbaccess.dll`
- **Madden08.Server** (C# .NET 9.0): ASP.NET Core Web API with thread-safe file access
- **madden-08-ui** (React 19 + Vite): Frontend SPA

## Build & Run Commands

### Full Application (Recommended)
```powershell
.\start-app.ps1
```

### Backend (.NET)
```bash
dotnet restore
dotnet build --configuration release
dotnet run --project Madden08.Server
```

### Frontend (React)
```bash
cd madden-08-ui
npm install
npm run dev      # Dev server on port 5173
npm run build    # Production build
npm run lint     # ESLint
```

### Tests
```bash
dotnet test                                    # All tests
dotnet test --filter "GetCitiesTest"           # Single test by name
dotnet test --filter "FullyQualifiedName~MaddenAPITests"  # Tests in class
```

## Critical Architecture Constraints

### 1. x64 Architecture Required
`tdbaccess.dll` is 64-bit only. The server project has `<PlatformTarget>x64</PlatformTarget>`.

### 2. Immutable Domain Records
All domain objects are C# `record` types. Never assign to properties directly.

```csharp
// WRONG - compile error
player.FirstName = "Tom";

// CORRECT - use 'with' expression
var updated = player with { FirstName = "Tom" };
```

### 3. Thread Safety via Locking
`tdbaccess.dll` is NOT thread-safe. `MaddenService` uses `SemaphoreSlim` to serialize all API calls. All controller operations go through `MaddenService.Execute<T>()`.

### 4. Explicit Persistence
Changes are staged in memory until explicitly saved:
```csharp
api.Update(updatedPlayer);   // Stage in memory
api.CompactAndSave();        // Write to disk
api.Reload();                // Discard changes, re-read file
```

### 5. File Format Differences
`.fra` (Franchise) files have full data. `.ros` (Roster) files lack many fields. Use `TryGet` patterns when reading raw table data.

### 6. No Add/Delete Operations
You cannot create new players/teams or delete records. You can only modify existing records (e.g., move players to Free Agency).

### 7. Workspace-first; never write to the game
All editing happens in a workspace: a full recursive copy of the game data folder (Settings → `GameSettings`), made by
`ModKit/WorkspaceCreator` (modes game / folder / file; origins and baseline in `workspace.json`). The workspace root
mirrors `Documents\Madden NFL 08`; bookkeeping lives in `_`-prefixed folders. `GameWriteGuard` refuses saves under the
game's data/install folders; only `ModKit/ModInstaller` (Install to Game) writes there. Don't add code that writes to
game paths or reads `MyDocuments` directly: use `GameSettings`.

## Key Files

- `Madden08.API/src/MaddenAPI.cs` - Main API facade with lazy-loaded table properties
- `Madden08.Server/Services/MaddenService.cs` - Thread-safe singleton wrapping API access
- `madden-08-ui/src/api.js` - Axios client with all API endpoints
- `madden-08-ui/src/App.jsx` - Main router and file state

## Technical Documentation

- `docs/MMAP-DDS-FORMAT-GUIDE.md` - **Essential reading** for working with team logos and textures. Covers TERF container format, MMAP texture format, DDS P8 format, and critical gotchas (palette offset indirection, RGBA→BGRA conversion)
- `docs/IMAGE-REPLACEMENT-STRATEGY.md` - Comprehensive plan for implementing image replacement in .dat files. Includes code examples, data flow diagrams, and implementation phases
- `docs/AI_DEVELOPER_GUIDE.md` - Additional development guidance

## C# Patterns

```csharp
// Lazy loading
public List<Player> Players => _players ??= LoadTable(Tables.Players);

// Functional update with helper methods
var updatedAttrs = player.Attributes.WithSPD(99).WithACC(95);
var updatedPlayer = player.WithAttributes(_ => updatedAttrs);

// Using pattern for API
using var api = MaddenAPI.Open("file.fra");
```

## React Patterns

- Functional components with hooks only
- Named exports: `export function PlayerList({ onSelectPlayer })`
- API calls via `src/api.js` axios client
- Loading states for all async operations
