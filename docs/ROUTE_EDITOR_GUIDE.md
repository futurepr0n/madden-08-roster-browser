# Route Editor Guide

> **Getting edits into the game (2026-12-11, verified in game).** Full reference:
> `fatboy-football/docs/analysis/playbook-editing-pipeline.md`.
> 1. Close Madden. Load `Documents\Madden NFL 08\GAMEDATA.dat` (that's the file the game reads, not `data0`).
> 2. Pick **Type** and **Playbook** by its in-game name (e.g. "CHI - B.Johnson (entry 40)"); the note shows which
>    head coaches use it in games.
> 3. Edit routes (points are steps from the previous point; ≤10 game steps; the editor converts to the game's
>    format) and formations (per **set**, e.g. "Shotgun — 4WR"; off-field moves are refused).
> 4. **Install to Game** writes `Documents\Madden NFL 08\GAMEDATA.dat` with a `.before_install_<time>` backup.
> 5. In Madden, pick the playbook by name (e.g. Practice) and run the play.
> 6. For a whole mod (rosters, coaches, art, playbooks) use the **Install to Game** page; tick the roster file you load
>    in the game so coach/roster edits take effect (the game reads coaches from the loaded roster, not DB_TEMPLATES).


This document describes the playbook route editor functionality in the Madden 08 Editor, including the session copy system for safe editing and the unified visual/coordinate editor.

## Overview

The Route Editor allows you to modify player routes in Madden 08 playbooks. Routes are defined as a series of waypoints with X/Y offsets relative to the player's starting position.

### Supported Playbook Sources

1. **GAMEDATA.dat** - The main game data archive containing all team playbooks
2. **TERF Entries** - Individual playbook entries from uploaded .dat archives
3. **Standalone .db Files** - Individual playbook files (e.g., `Steelers_Offensive.db`)

## Features

### 1. GAMEDATA.dat Source Indicator

When viewing playbooks, a prominent banner shows which GAMEDATA.dat file is being used:

```
+------------------------------------------------------------------+
| [package icon] Playbook File: GAMEDATA-tweaked.dat  samples/  [Modified] |
+------------------------------------------------------------------+
```

**Key elements:**
- **File name**: The GAMEDATA.dat file currently loaded
- **Directory**: Parent folder (e.g., "samples/")
- **Modified badge**: Appears when you have unsaved changes (session copy exists)
- **Tooltip**: Hover to see the full file path

The indicator also appears in the header bar (LoadedFilesBar) when viewing the Playbooks tab.

**Download Button**: A download button is always available in the source banner:
- When no modifications exist, downloads the original GAMEDATA.dat
- When modifications exist, downloads the modified session copy

### 1b. Standalone Playbook Files

You can upload individual playbook .db files (e.g., `Steelers_Offensive.db`, `Bears_Defensive.db`) directly:

1. Click "Load File" and select a .db file
2. The app automatically detects if it's a playbook (has PLYL/ARTL tables)
3. You're redirected to the Playbook tab with the file loaded
4. The file appears in the LoadedFilesBar with a green indicator

**Team Detection**: The app attempts to detect the team name and playbook type from the filename:
- `Steelers_Offensive.db` → Team: Steelers, Type: Offensive
- `Bears_Defensive.db` → Team: Bears, Type: Defensive

### 2. Route Editor Panel

When you click on a player in the play diagram, the Route Editor panel opens on the right side with two tabs:

#### Templates Tab
Quick route selection from predefined templates:
- Filter by position (WR, HB, TE, etc.)
- Filter by category (Short, Medium, Deep, etc.)
- Search by name
- Hover to preview, click to apply

#### Edit Tab (Unified Visual + Coordinates)
Combined editor for precise route customization:

```
+----------------------------------+
|   [Mini Visual Diagram]          |
|   - Drag cyan waypoints          |
|   - Double-click to add waypoint |
|   - Numbers show segment order   |
+----------------------------------+
| X: lateral, Y: depth             |
| # | X (yd) | Y (yd) | Cmd  |     |
|---|--------|--------|------|-----|
| 1 | [  0 ] | [ -8 ] | Run  | [x] |
| 2 | [  5 ] | [-15 ] | Run  | [x] |
+----------------------------------+
| [+ Add Segment]  [Apply Changes] |
+----------------------------------+
```

**Visual Editor:**
- **Drag** waypoint handles to reposition (cursor shows "grab")
- **Double-click** on the canvas to add a new waypoint at that position
- Coordinates update in real-time in the table below
- Green circle = player start position
- Cyan path = current route
- Shows "crosshair" cursor when you can add more segments (max 5)

**Coordinate Table:**
- Directly edit X/Y values (-127 to +127 range)
- X: Lateral offset (+ = right, - = left)
- Y: Depth offset (- = upfield/toward end zone, + = backfield)
- Command: Move, Run, Hold, Zone, Block, End, Motion
- Maximum 5 segments per route

### 2b. Field Style Options

A dropdown selector above the play diagram lets you choose different field backgrounds:

| Style | Description |
|-------|-------------|
| Default (Green) | Simple SVG green background |
| Blank Field | field_blank_resized.jpg |
| Offense View | field_blank_resized_Offense.jpg |
| Green Field | field_blank_resized_green.jpg |
| Desaturated | field_blank_resized_Desaturated.jpg |
| Dead Grass | field_blank_resized_dead.jpg |
| Field 2 | field_2.jpg |
| Lines Only | field_blank_lines.png |
| Full Lines | field_full_blank_lines.png |

Field images are served from `/resources/` on the backend.

### 3. Session Copy System

The editor uses a "copy-on-write" pattern to protect your original GAMEDATA.dat:

```
Original File                    Session Copy
GAMEDATA.dat  ----[first edit]----> GAMEDATA_abc123_session.dat
     |                                    |
     |                              [all edits here]
     |                                    |
     +-----[Save to Original]-------------+
                  or
           [Reset] (discard session)
                  or
           [Download Modified]
```

**How it works:**
1. **First edit**: A session copy is created in the `uploads/` folder
2. **Subsequent edits**: All changes go to the session copy
3. **Original is untouched**: Until you explicitly save

**Session Actions (in footer):**
- **Save Changes**: Writes pending route changes to session copy
- **Download Modified**: Downloads the modified GAMEDATA.dat file
- **Save to Original**: Overwrites original file (creates timestamped backup)
- **Reset**: Discards all changes, reverts to original

### 4. Route Data Format

Routes are stored in the ARTL (Art List) table with up to 5 segments:

| Field | Description | Range |
|-------|-------------|-------|
| `acnt` | Segment count | 1-5 |
| `ax01`-`ax05` | X offset for each segment | -127 to +127 |
| `ay01`-`ay05` | Y offset for each segment | -127 to +127 |
| `sp01`-`sp05` | Command type | See below |
| `au01`-`au05` | Bezier control U | -127 to +127 |
| `av01`-`av05` | Bezier control V | -127 to +127 |
| `ct01`-`ct05` | Control type | 0 or 1 |

**Command Types:**
| Hex | Name | Description |
|-----|------|-------------|
| 0x13 | Move | Walk to position |
| 0x14 | Run | Sprint to position (most common) |
| 0x1E | Hold | Stay at position |
| 0x21 | Zone | Zone coverage position |
| 0x25 | Block | Blocking assignment |
| 0x26 | End | Route terminator |
| 0x33 | Motion | Pre-snap motion |

## API Endpoints

### Status & Configuration

```
GET /api/playbook/gamedata/status
```
Returns GAMEDATA.dat availability and session status:
```json
{
  "available": true,
  "path": "C:/path/to/GAMEDATA.dat",
  "fileName": "GAMEDATA-tweaked.dat",
  "directory": "samples/",
  "hasSessionCopy": true,
  "playbooks": [...]
}
```

```
POST /api/playbook/gamedata/setpath
Body: { "path": "C:/custom/path/GAMEDATA.dat" }
```
Sets a custom GAMEDATA.dat path.

```
POST /api/playbook/gamedata/resetpath
```
Resets to the default GAMEDATA.dat path.

### Standalone Playbook File

```
GET /api/playbook/current
```
Returns playbook data from the currently loaded TDB file (for standalone .db playbooks):
```json
{
  "isValid": true,
  "source": "current",
  "fileName": "Steelers_Offensive.db",
  "fileSize": 123456,
  "tables": [...],
  "plays": [...],
  "routeArt": [...],
  "formations": [...]
}
```

```
GET /api/explorer/filetype
```
Checks if the currently loaded file is a playbook or roster:
```json
{
  "isOpen": true,
  "fileType": "playbook",
  "isPlaybook": true,
  "isRoster": false,
  "teamHint": "Steelers",
  "playbookTypeHint": "offensive"
}
```

### Route Updates

```
PUT /api/playbook/routes
Body: {
  "entryIndex": 48,
  "changes": [{
    "playId": 123,
    "slotIndex": 3,
    "routePoints": [
      { "xOffset": 0, "yOffset": -10, "command": 20 },
      { "xOffset": 5, "yOffset": -20, "command": 20 }
    ]
  }]
}
```
Updates routes in a playbook. Writes to session copy.

### Session Management

```
GET /api/playbook/gamedata/download
```
Downloads the modified session copy as a .dat file (requires active session).

```
GET /api/playbook/gamedata/download-original
```
Downloads the original GAMEDATA.dat file (without modifications).

```
POST /api/playbook/gamedata/save
```
Saves session copy to original file (creates backup first).
Response:
```json
{
  "success": true,
  "backup": "GAMEDATA.dat.backup_20240115_143022",
  "message": "Changes saved to original file"
}
```

```
POST /api/playbook/gamedata/reset
```
Discards session copy and reverts to original.

## Frontend API (api.js)

```javascript
import { playbookApi } from './api';

// Get status
const status = await playbookApi.getGameDataStatus();

// Update routes
await playbookApi.updateRoutes(entryIndex, [
  { playId: 123, slotIndex: 3, routePoints: [...] }
]);

// Download modified file
const blob = await playbookApi.downloadGameData();

// Save to original
await playbookApi.saveGameData();

// Reset to original
await playbookApi.resetGameData();
```

## File Structure

```
Madden08.Server/
  Services/
    PlaybookService.cs      # Session copy logic, route updates
  Controllers/
    PlaybookController.cs   # API endpoints
  uploads/                  # Session copies stored here

madden-08-ui/src/
  api.js                    # API client methods
  components/
    PlaybookBrowser.jsx     # Main playbook UI, state management
    RouteSelector.jsx       # Route editor panel (Templates + Edit tabs)
    RouteVisualEditor.jsx   # Full-size visual editor (legacy)
    LoadedFilesBar.jsx      # Header bar showing loaded files
```

## Workflow Example

1. **Open Playbook Browser** - Navigate to Playbooks tab
2. **Select a playbook** - Choose team and offensive/defensive
3. **Select a play** - Click on a play in the list
4. **Click a player** - Click the player icon in the diagram
5. **Edit the route**:
   - Use Templates tab for quick selection, or
   - Use Edit tab for precise visual/coordinate editing
6. **Apply changes** - Click "Apply Changes" button
7. **Save to session** - Click "Save Changes" in footer
8. **Export or save permanently**:
   - "Download Modified" to get the .dat file
   - "Save to Original" to update the game file
   - "Reset" to discard all changes

## Technical Notes

### State Synchronization Fix
After applying a route, the `selectedSlot` state is updated with the new route data to ensure the editor immediately reflects the changes. This prevents the UI from showing stale data.

### Session Copy Naming
Session copies use an MD5 hash of the original file to create unique names:
```
{filename}_{hash8}_session.dat
```
Example: `GAMEDATA_a1b2c3d4_session.dat`

### Backup Files
When saving to original, timestamped backups are created:
```
GAMEDATA.dat.backup_20240115_143022
```

### Coordinate System
- **Origin**: Player's starting position on the play diagram
- **X-axis**: Lateral movement (positive = right from player's perspective)
- **Y-axis**: Depth (negative = toward opponent's end zone)
- **Scale**: 1 unit = 1 yard (approximately)
