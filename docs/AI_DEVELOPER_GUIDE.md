# AI Agent & Developer Guide: Madden 08 API

This guide provides technical context for AI agents and developers building applications on top of the `Madden08.API`.

## Core Architecture

### 1. Dependencies & Environment
-   **Native Library**: The API relies on `tdbaccess.dll`, which is a **64-bit (x64)** native library.
-   **Process Architecture**: Your application (or the server hosting the API) **MUST** run as a 64-bit process.
    -   *IIS/ASP.NET*: Ensure the Application Pool is set to `Enable 32-Bit Applications = False`.
    -   *VS Code/Debugger*: Ensure `platform` is set to `x64`.

### 2. Immutability & Record Pattern
The API uses C# `record` types for all domain objects (`Player`, `Team`, etc.). This means objects are **immutable**. You cannot modify properties in place.

**Incorrect:**
```csharp
player.FirstName = "Tom"; // Compile Error
api.Update(player);
```

**Correct:**
```csharp
var updatedPlayer = player with { FirstName = "Tom" };
api.Update(updatedPlayer);
```

### 3. State Management & Persistence
-   **Staging**: Calling `api.Update(player)` only *stages* the change in memory. It does **not** write to the file immediately.
-   **Persisting**: You **MUST** call `api.CompactAndSave()` to confirm changes to the disk.
-   **Reverting**: usage `api.Reload()` to discard staged changes and re-read the file.

### 4. Robustness & Field Access (Critical for AI)
Madden files vary significantly between "Franchise" (`.fra`) and "Roster" (`.ros`) files. Roster files often lack many fields (e.g., historical stats, coaching records).

-   **Do NOT** assume all fields exist.
-   **Use TryGet**: The backend code should implement and use `TryGetInt`/`TryGetString` patterns when reading raw table data to prevent crashes. *See the `TableRecord.cs` implementation in this codebase for the reference implementation of robust loading.*

### 5. Thread Safety (Server-Side)
The underlying `tdbaccess.dll` is **NOT thread-safe**.
-   **Concurrency**: You cannot execute multiple read/write operations simultaneously.
-   **Locking**: If building a web server (like `Madden08.Server`), you **MUST** implement a Global Lock (e.g., `SemaphoreSlim`) around all API calls.
-   **Race Conditions**: Frontend requests (e.g., fetching Teams and Players in parallel) will crash the server without this locking mechanism.

## Common Code Patterns

### Loading a File
```csharp
using var api = MaddenAPI.Open("ROSTER.ROS");
```

### Updating a Player Attribute
```csharp
// 1. Find
var player = api.Players.First(p => p.Id == 1234);

// 2. Modify (Functional Pattern)
var updatedAttributes = player.Attributes.WithSPD(99).WithACC(95);
var updatedPlayer = player.WithAttributes(_ => updatedAttributes);

// 3. Stage
api.Update(updatedPlayer);

// 4. Commit
api.CompactAndSave();
```

### Filtering Data
Since `api.Players` returns a standard `List<Player>`, you can use standard LINQ.
```csharp
var bearsPlayers = api.Players
    .Where(p => p.TeamId == 17) // 17 = Bears
    .ToList();
```

### 6. Capabilities & Limitations
-   **Modifying**: Fully Supported. You can rename teams, change player stats, etc.
-   **Adding/Removing**: **NOT Supported**. The API matches records by their internal `Record` ID index.
    -   *You cannot create new players or teams.*
    -   *You cannot delete players (only move them to Free Agency).*
