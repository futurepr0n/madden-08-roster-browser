import React, { useState, useEffect, useMemo, useRef } from 'react';
import { PlayDiagram, PlayDiagramGrid, EmptyPlayDiagram, FIELD_STYLES } from './PlayDiagram';
import { RouteSelectorPanel } from './RouteSelector';
import { PlayRosterTable } from './PlayRosterTable';
import { RouteVisualEditor } from './RouteVisualEditor';
import { playbookApi, terfApi, playersApi, filesApi } from '../api';
import { PlaygroundFilePicker } from './PlaygroundFilePicker';
import { artlToRelativePoints } from '../utils/artlRoute';

// Position mapping: epos value -> position name
// Based on SETP equipment position field
const EPOS_TO_POSITION = {
    0: 'QB', 1: 'HB', 2: 'FB', 3: 'WR', 4: 'WR', 5: 'TE',
    6: 'LT', 7: 'LG', 8: 'C', 9: 'RG', 10: 'RT',
    13: 'FB', 15: 'TE', 16: 'WR', 17: 'WR', 20: 'HB'
};

// Map epos to depth chart position key
const EPOS_TO_DEPTH_POSITION = {
    0: 'QB', 1: 'HB', 2: 'FB', 3: 'WR', 4: 'WR', 5: 'TE',
    6: 'LT', 7: 'LG', 8: 'C', 9: 'RG', 10: 'RT',
    13: 'FB', 15: 'TE', 16: 'WR', 17: 'WR', 20: 'HB'
};

// Team names in alphabetical order (matches GAMEDATA.dat entry indices)
const TEAMS = [
    { index: 0, name: 'Bears', city: 'Chicago' },
    { index: 1, name: 'Bengals', city: 'Cincinnati' },
    { index: 2, name: 'Bills', city: 'Buffalo' },
    { index: 3, name: 'Broncos', city: 'Denver' },
    { index: 4, name: 'Browns', city: 'Cleveland' },
    { index: 5, name: 'Buccaneers', city: 'Tampa Bay' },
    { index: 6, name: 'Cardinals', city: 'Arizona' },
    { index: 7, name: 'Chargers', city: 'San Diego' },
    { index: 8, name: 'Chiefs', city: 'Kansas City' },
    { index: 9, name: 'Colts', city: 'Indianapolis' },
    { index: 10, name: 'Cowboys', city: 'Dallas' },
    { index: 11, name: 'Dolphins', city: 'Miami' },
    { index: 12, name: 'Eagles', city: 'Philadelphia' },
    { index: 13, name: 'Falcons', city: 'Atlanta' },
    { index: 14, name: '49ers', city: 'San Francisco' },
    { index: 15, name: 'Giants', city: 'New York' },
    { index: 16, name: 'Jaguars', city: 'Jacksonville' },
    { index: 17, name: 'Jets', city: 'New York' },
    { index: 18, name: 'Lions', city: 'Detroit' },
    { index: 19, name: 'Packers', city: 'Green Bay' },
    { index: 20, name: 'Panthers', city: 'Carolina' },
    { index: 21, name: 'Patriots', city: 'New England' },
    { index: 22, name: 'Raiders', city: 'Oakland' },
    { index: 23, name: 'Rams', city: 'St. Louis' },
    { index: 24, name: 'Ravens', city: 'Baltimore' },
    { index: 25, name: 'Redskins', city: 'Washington' },
    { index: 26, name: 'Saints', city: 'New Orleans' },
    { index: 27, name: 'Seahawks', city: 'Seattle' },
    { index: 28, name: 'Steelers', city: 'Pittsburgh' },
    { index: 29, name: 'Texans', city: 'Houston' },
    { index: 30, name: 'Titans', city: 'Tennessee' },
    { index: 31, name: 'Vikings', city: 'Minnesota' }
];

/**
 * PlaybookBrowser - Page component for browsing and viewing playbook data
 *
 * Supports multiple modes:
 * 1. Loading from uploaded TERF (.dat) file by entry index
 * 2. Loading from user's GAMEDATA.dat by selecting a team
 * 3. Loading from currently open TDB file
 */
export function PlaybookBrowser({ currentFile, playbookFile, selectedEntry, onClearEntry, onClearPlaybookFile, onGameDataInfoChange, currentWorkspace, onPlaybookSourceLoaded }) {
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [gameDataAvailable, setGameDataAvailable] = useState(false);
    const [gameDataPath, setGameDataPath] = useState('');
    const [gameDataSource, setGameDataSource] = useState({ fileName: '', directory: '', hasSessionCopy: false });
    const [quickBmsAvailable, setQuickBmsAvailable] = useState(false);
    const [showDeployGuide, setShowDeployGuide] = useState(false);
    const [deployResult, setDeployResult] = useState(null);

    // Source mode: 'terf' (uploaded .dat), 'gamedata' (user's GAMEDATA.dat), 'file' (loaded .db)
    const [sourceMode, setSourceMode] = useState('gamedata');

    // Team/playbook selection (for gamedata mode)
    const [selectedTeam, setSelectedTeam] = useState(null);
    // Playbooks as the game lists them (DB_TEMPLATES PLAB): { name, type, entryIndex, bgid, headCoaches }
    const [catalog, setCatalog] = useState([]);
    const [selectedPlaybookEntry, setSelectedPlaybookEntry] = useState(null);
    // The GAMEDATA entry whose data is on screen; saves go here, never to a recomputed picker value.
    const [loadedEntryIndex, setLoadedEntryIndex] = useState(null);
    const loadRequestRef = useRef(0);
    const [playbookType, setPlaybookType] = useState('offensive');

    // Playbook data
    const [playbookData, setPlaybookData] = useState(null);
    const [formations, setFormations] = useState([]);
    const [plays, setPlays] = useState([]);

    // View state
    const [selectedFormation, setSelectedFormation] = useState(null);
    const [selectedPlay, setSelectedPlay] = useState(null);
    const [viewMode, setViewMode] = useState('grid');
    const [playTypeFilter, setPlayTypeFilter] = useState('all');

    // Player/roster data for showing player names on diagrams
    const [depthChartData, setDepthChartData] = useState(null);
    const [rosterLoaded, setRosterLoaded] = useState(false);

    // Route editing state
    const [selectedSlot, setSelectedSlot] = useState(null);
    const [pendingRouteChanges, setPendingRouteChanges] = useState(new Map());  // Map of playId -> Map of slotIndex -> route
    const [previewRoute, setPreviewRoute] = useState(null);  // Route being previewed on hover
    const [saving, setSaving] = useState(false);
    const [saveError, setSaveError] = useState(null);
    const [saveSuccess, setSaveSuccess] = useState(false);
    const [visualEditMode, setVisualEditMode] = useState(false);  // Visual route editor overlay
    const [fieldStyle, setFieldStyle] = useState('default');  // Field background style

    // Inline editing state
    const [editingPlayName, setEditingPlayName] = useState(null);  // { playId, name }
    const [editingPlayType, setEditingPlayType] = useState(null);  // { playId, type }
    const [editingFormationName, setEditingFormationName] = useState(null);  // { formationId, name }

    // Import modal state
    const [showImportPanel, setShowImportPanel] = useState(false);
    const [allEntries, setAllEntries] = useState([]);
    const [selectedImportSlot, setSelectedImportSlot] = useState(null);
    const [importFile, setImportFile] = useState(null);
    const [importing, setImporting] = useState(false);
    const [importError, setImportError] = useState(null);

    // Validation state
    const [validationResult, setValidationResult] = useState(null);
    const [validating, setValidating] = useState(false);
    const [showValidation, setShowValidation] = useState(false);

    // Check GAMEDATA.dat availability on mount
    useEffect(() => {
        checkGameDataStatus();
    }, []);

    // Report gameDataInfo to parent when it changes
    useEffect(() => {
        if (onGameDataInfoChange) {
            onGameDataInfoChange({
                fileName: gameDataSource.fileName,
                directory: gameDataSource.directory,
                hasSessionCopy: gameDataSource.hasSessionCopy,
                path: gameDataPath
            });
        }
    }, [gameDataSource, gameDataPath, onGameDataInfoChange]);

    // Load from TERF entry when passed via props
    useEffect(() => {
        if (selectedEntry) {
            setSourceMode('terf');
            // Set playbook type based on TERF entry metadata
            if (selectedEntry.playbookType) {
                setPlaybookType(selectedEntry.playbookType.toLowerCase());
            }
            loadFromTerfEntry(selectedEntry.index);
        }
    }, [selectedEntry]);

    // Load from standalone playbook file when passed via props
    useEffect(() => {
        if (playbookFile) {
            setSourceMode('file');
            // Set playbook type based on filename hint
            if (playbookFile.playbookTypeHint) {
                setPlaybookType(playbookFile.playbookTypeHint);
            }
            loadFromCurrentFile();
        }
    }, [playbookFile]);

    // Reset browser state when standalone playbook file is closed externally
    useEffect(() => {
        if (!playbookFile && sourceMode === 'file') {
            setSourceMode('gamedata');
            setPlaybookData(null);
            setPlays([]);
            setFormations([]);
            setSelectedFormation(null);
            setSelectedPlay(null);
            setSelectedSlot(null);
            setPendingRouteChanges(new Map());
            setPreviewRoute(null);
            setSaveError(null);
            setSaveSuccess(false);
            setVisualEditMode(false);
        }
    }, [playbookFile]);

    // Reset browser state when TERF entry is cleared externally
    useEffect(() => {
        if (!selectedEntry && sourceMode === 'terf') {
            setSourceMode('gamedata');
            setPlaybookData(null);
            setPlays([]);
            setFormations([]);
            setSelectedFormation(null);
            setSelectedPlay(null);
            setSelectedSlot(null);
            setPendingRouteChanges(new Map());
            setPreviewRoute(null);
            setSaveError(null);
            setSaveSuccess(false);
            setVisualEditMode(false);
        }
    }, [selectedEntry]);

    const checkGameDataStatus = async () => {
        try {
            // Check the current status - don't auto-load any files
            // User must explicitly select a file via LoadedFilesBar or FileLoader
            const status = await playbookApi.getGameDataStatus();
            setGameDataAvailable(status.available);
            setGameDataPath(status.path);
            setGameDataSource({
                fileName: status.fileName || '',
                directory: status.directory || '',
                hasSessionCopy: status.hasSessionCopy || false
            });
            setQuickBmsAvailable(status.quickBmsAvailable || false);
            setCatalog(status.playbooks || []);
        } catch (err) {
            console.log('GAMEDATA.dat check failed:', err.message);
            setGameDataAvailable(false);
        }
        setLoading(false);
    };

    // Handle file selected from workspace picker
    const handleWorkspaceFileLoaded = (result) => {
        if (onPlaybookSourceLoaded) {
            onPlaybookSourceLoaded(result);
        }
        // Re-check gamedata status since workspace may have set the path
        checkGameDataStatus();
    };

    // Load playbook when team or type changes (gamedata mode)
    useEffect(() => {
        if (sourceMode === 'gamedata' && (selectedTeam !== null || selectedPlaybookEntry !== null)) {
            loadTeamPlaybook(selectedTeam, playbookType);
        }
    }, [selectedTeam, playbookType, sourceMode, selectedPlaybookEntry]);

    // Check if roster file is loaded and fetch depth chart
    useEffect(() => {
        setRosterLoaded(!!currentFile);
    }, [currentFile]);

    // Fetch depth chart when team is selected and roster is loaded
    useEffect(() => {
        if (selectedTeam !== null && currentFile) {
            fetchDepthChart(selectedTeam);
        } else {
            setDepthChartData(null);
        }
    }, [selectedTeam, currentFile]);

    const fetchDepthChart = async (teamIndex) => {
        try {
            // Convert playbook team index to actual team ID
            // Team IDs in the roster are typically team index + some offset
            // For now, assume team index maps directly to team filter
            const response = await playersApi.getDepthCharts(teamIndex);
            setDepthChartData(response.data);
        } catch (err) {
            console.log('Failed to fetch depth chart:', err.message);
            setDepthChartData(null);
        }
    };

    // Build player lookup map from depth chart data
    // Stores FULL array of players per position, sorted by depth
    const playersByPosition = useMemo(() => {
        if (!depthChartData?.positions) return new Map();

        const map = new Map();
        Object.entries(depthChartData.positions).forEach(([position, players]) => {
            if (players && players.length > 0) {
                // Store all players sorted by depth (ascending)
                const sorted = [...players].sort((a, b) => (a.depth || 99) - (b.depth || 99));
                map.set(position, sorted);
            }
        });
        return map;
    }, [depthChartData]);

    // Create a player getter factory that tracks position occurrences
    // Call this once at the start of rendering a play to get a fresh occurrence tracker
    const createPlayerGetter = () => {
        const positionOccurrence = new Map();

        return (slot) => {
            if (!playersByPosition.size) return null;

            const position = EPOS_TO_DEPTH_POSITION[slot.epos];
            if (!position) return null;

            // Get occurrence count for this position (0-indexed)
            const occurrence = positionOccurrence.get(position) || 0;
            positionOccurrence.set(position, occurrence + 1);

            // Get all players at this position
            const positionPlayers = playersByPosition.get(position);
            if (!positionPlayers || positionPlayers.length === 0) return null;

            // Get the Nth player (WR1, WR2, WR3...) or wrap around if not enough
            const playerEntry = positionPlayers[occurrence % positionPlayers.length];
            if (!playerEntry?.player) return null;

            return {
                name: `${playerEntry.player.firstName?.[0] || ''}. ${playerEntry.player.lastName || ''}`,
                fullName: `${playerEntry.player.firstName || ''} ${playerEntry.player.lastName || ''}`,
                ovr: playerEntry.player.attributes?.ovr || 0,
                position: position,
                depth: playerEntry.depth || (occurrence + 1),
                jerseyNumber: playerEntry.player.jerseyNum
            };
        };
    };

    // Note: getPlayerForSlot was replaced by createPlayerGetter which properly
    // tracks position occurrences (WR1, WR2, WR3 get different players)

    // Load from TERF entry
    const loadFromTerfEntry = async (entryIndex) => {
        setLoading(true);
        setError(null);
        setPlaybookData(null);
        setPlays([]);
        setFormations([]);
        setSelectedFormation(null);
        setSelectedPlay(null);

        try {
            const data = await terfApi.getEntryAsPlaybook(entryIndex);

            if (!data.isValid) {
                setError(data.error || 'Invalid playbook data');
                setLoading(false);
                return;
            }

            // Use the same processing as loadTeamPlaybook
            processPlaybookData(data);

        } catch (err) {
            setError(err.response?.data?.error || err.message || 'Failed to load playbook');
        } finally {
            setLoading(false);
        }
    };

    // Load from currently open TDB file (standalone .db playbook)
    const loadFromCurrentFile = async () => {
        setLoading(true);
        setError(null);
        setPlaybookData(null);
        setPlays([]);
        setFormations([]);
        setSelectedFormation(null);
        setSelectedPlay(null);

        try {
            const data = await playbookApi.getCurrentPlaybook();

            if (!data.isValid) {
                setError(data.error || 'Invalid playbook data');
                setLoading(false);
                return;
            }

            // Use the same processing as other load functions
            processPlaybookData(data);

        } catch (err) {
            setError(err.response?.data?.error || err.message || 'Failed to load playbook from file');
        } finally {
            setLoading(false);
        }
    };

    // Common function to process playbook data from any source
    const processPlaybookData = (data) => {
        setPlaybookData(data);

        // Build SETL -> player positions map from SETP
        // SETP contains artx/arty (route art coordinates) and tabo (slot 0-10)
        const setlPlayerMap = new Map();
        if (data.setPlayers && data.setPlayers.length > 0) {
            data.setPlayers.forEach(sp => {
                const setlId = sp.SETL || sp.setl;
                if (!setlPlayerMap.has(setlId)) {
                    setlPlayerMap.set(setlId, []);
                }
                // tabo is 1-indexed (1-11), convert to 0-indexed (0-10) to match PLYS poso
                const tabo = sp.tabo ?? sp.TABO ?? 1;
                setlPlayerMap.get(setlId).push({
                    slot: tabo - 1,                     // Convert to 0-indexed slot (0-10)
                    artx: sp.artx ?? sp.ARTX ?? 90,     // X position for route art
                    arty: sp.arty ?? sp.ARTY ?? 90,     // Y position for route art
                    fmtx: sp.fmtx ?? sp.FMTX ?? 182,    // X position for formation display
                    fmty: sp.fmty ?? sp.FMTY ?? 90,     // Y position for formation display
                    dpos: sp.DPos ?? sp.dpos ?? 0,      // Depth position
                    epos: sp.EPos ?? sp.epos ?? 0       // Equipment position (position type)
                });
            });
        }

        // Build PLYL -> ARTL map from PLYS
        // PLYS links each player slot in a play to its ARTL record
        const playArtlMap = new Map();
        if (data.playSlots && data.playSlots.length > 0) {
            data.playSlots.forEach(ps => {
                const plylId = ps.PLYL || ps.plyl;
                if (!playArtlMap.has(plylId)) {
                    playArtlMap.set(plylId, new Map());
                }
                // Map slot (poso) to ARTL ID
                playArtlMap.get(plylId).set(ps.poso ?? ps.POSO ?? 0, ps.ARTL || ps.artl);
            });
        }

        // Build ARTL lookup by ID
        const artlById = new Map();
        if (data.routeArt && data.routeArt.length > 0) {
            data.routeArt.forEach(art => {
                artlById.set(art.ARTL || art.artl, art);
            });
        }

        // Process formations (PBFM)
        if (data.formations && data.formations.length > 0) {
            const processedFormations = data.formations.map(f => ({
                formationId: f.PBFM || f.pbfm || 0,
                name: f.name || f.NAME || 'Unknown',
                type: f.FTYP || f.ftyp || 1,
                order: f.ord_ || 0
            }));
            setFormations(processedFormations);
        }

        // Create play link map (PBPL links PLYL to PBST)
        const playLinkMap = new Map();
        if (data.playLinks) {
            data.playLinks.forEach(link => {
                playLinkMap.set(link.PLYL || link.plyl, {
                    pbst: link.PBST || link.pbst,
                    order: link.ord_ || 0
                });
            });
        }

        // Create substack to formation map (PBST)
        const substackFormationMap = new Map();
        if (data.subStacks) {
            data.subStacks.forEach(ss => {
                substackFormationMap.set(ss.PBST || ss.pbst, ss.PBFM || ss.pbfm);
            });
        }

        // Process plays (PLYL) with proper player positions and routes
        if (data.plays && data.plays.length > 0) {
            const processedPlays = data.plays.map((play, index) => {
                const playId = play.PLYL || play.plyl || index;
                const setlId = play.SETL || play.setl || 0;
                const playLink = playLinkMap.get(playId);
                const formationId = playLink
                    ? substackFormationMap.get(playLink.pbst) || 0
                    : 0;

                // Get player positions for this play's formation set
                const playerPositions = setlPlayerMap.get(setlId) || [];

                // Get ARTL mappings for this play
                const artlMap = playArtlMap.get(playId) || new Map();

                // Build slots with positions and routes
                const slots = [];
                for (let slot = 0; slot < 11; slot++) {
                    const playerPos = playerPositions.find(p => p.slot === slot);
                    const artlId = artlMap.get(slot);
                    const artl = artlId !== undefined ? artlById.get(artlId) : null;

                    // Extract route points from ARTL
                    const routePoints = artl ? extractRoutePoints(artl) : [];

                    slots.push({
                        slot,
                        // Use art coordinates for route rendering (centered at ~90,90)
                        artx: playerPos?.artx ?? 90,
                        arty: playerPos?.arty ?? 90,
                        // Use formation coordinates for display (centered at ~182,90)
                        fmtx: playerPos?.fmtx ?? 182,
                        fmty: playerPos?.fmty ?? 90,
                        dpos: playerPos?.dpos ?? 0,
                        epos: playerPos?.epos ?? 0,
                        hasRoute: routePoints.length > 0,
                        routePoints
                    });
                }

                return {
                    playId,
                    name: play.name || play.NAME || `Play ${index + 1}`,
                    formationId,
                    setlId,
                    type: play.PLYT || play.plyt || 0,
                    risk: play.risk || 0,
                    motion: play.motn || 0,
                    slots  // Now contains player positions AND routes
                };
            });

            setPlays(processedPlays);
        }
    };

    const loadTeamPlaybook = async (teamIndex, type, retryCount = 0) => {
        const requestId = ++loadRequestRef.current;      // newer loads make older responses stale
        const entryToLoad = selectedPlaybookEntry;
        setLoading(true);
        setLoadedEntryIndex(null);
        setPendingRouteChanges(new Map());               // pending edits belong to the previous playbook
        setError(null);
        setPlaybookData(null);
        setPlays([]);
        setFormations([]);
        setSelectedFormation(null);
        setSelectedPlay(null);

        try {
            const data = entryToLoad !== null
                ? await playbookApi.getPlaybookByEntry(entryToLoad)
                : await playbookApi.getTeamPlaybook(teamIndex, type);
            if (requestId !== loadRequestRef.current) return;   // a newer load started; ignore this one

            if (!data.isValid) {
                // Auto-retry once on "Failed to open" errors (transient tdbaccess.dll issue)
                const msg = data.errorMessage || '';
                if (retryCount < 1 && msg.includes('Failed to open')) {
                    console.warn(`Playbook load failed (attempt ${retryCount + 1}), retrying...`, msg);
                    await new Promise(r => setTimeout(r, 300));
                    return loadTeamPlaybook(teamIndex, type, retryCount + 1);
                }
                setError(msg || 'Invalid playbook data');
                setLoading(false);
                return;
            }

            setLoadedEntryIndex(data.entryIndex ?? entryToLoad ?? (type === 'offensive' ? teamIndex + 40 : teamIndex));
            processPlaybookData(data);

        } catch (err) {
            const msg = err.response?.data?.error || err.message || '';
            if (retryCount < 1 && msg.includes('Failed to open')) {
                console.warn(`Playbook load error (attempt ${retryCount + 1}), retrying...`, msg);
                await new Promise(r => setTimeout(r, 300));
                return loadTeamPlaybook(teamIndex, type, retryCount + 1);
            }
            setError(msg || 'Failed to load playbook');
        } finally {
            setLoading(false);
        }
    };

    // Extract route points from ARTL record (stored absolute; the editor works in relative steps)
    const extractRoutePoints = artlToRelativePoints;


    // Handle route selection from RouteSelector modal
    const handleRouteSelect = (slot, routeTemplate) => {
        if (!selectedPlay || !slot) return;

        // Convert route template to ARTL-compatible format
        const newRoutePoints = routeTemplate.points.map(pt => ({
            xOffset: pt.xOffset,
            yOffset: pt.yOffset,
            command: pt.command,
            controlType: pt.controlU !== 0 || pt.controlV !== 0 ? 1 : 0,
            controlU: pt.controlU || 0,
            controlV: pt.controlV || 0,
            artType: 0,
            isTerminator: false
        }));

        // Update the slot in the current play
        const updatedSlots = selectedPlay.slots.map(s => {
            if (s.slot === slot.slot) {
                return {
                    ...s,
                    hasRoute: newRoutePoints.length > 0,
                    routePoints: newRoutePoints,
                    pendingRoute: routeTemplate  // Track the template for display
                };
            }
            return s;
        });

        // Get the UPDATED slot reference for state (critical fix!)
        const updatedSlot = updatedSlots.find(s => s.slot === slot.slot);

        // Update selectedPlay with new slots
        const updatedPlay = { ...selectedPlay, slots: updatedSlots };
        setSelectedPlay(updatedPlay);

        // Also update in plays array so grid view reflects change
        setPlays(prevPlays => prevPlays.map(p =>
            p.playId === updatedPlay.playId ? updatedPlay : p
        ));

        // UPDATE selectedSlot with new route data so editor shows new values!
        // This is the critical fix - without this, the editor shows stale data
        setSelectedSlot(updatedSlot);

        // Track pending change for TDB write support
        setPendingRouteChanges(prev => {
            const newMap = new Map(prev);
            if (!newMap.has(updatedPlay.playId)) {
                newMap.set(updatedPlay.playId, new Map());
            }
            newMap.get(updatedPlay.playId).set(slot.slot, {
                routeTemplate: routeTemplate,
                routePoints: newRoutePoints,
                originalSlot: slot
            });
            return newMap;
        });

        // Clear preview (keep slot selected for more edits)
        setPreviewRoute(null);
    };

    // Check if a play has pending changes
    const hasPendingChanges = (playId) => {
        return pendingRouteChanges.has(playId) && pendingRouteChanges.get(playId).size > 0;
    };

    // Get count of pending changes
    const pendingChangeCount = useMemo(() => {
        let count = 0;
        for (const changes of pendingRouteChanges.values()) {
            count += changes.size;
        }
        return count;
    }, [pendingRouteChanges]);

    // Get entry index for current playbook
    const currentEntryIndex = useMemo(() => {
        if (sourceMode === 'terf' && selectedEntry) {
            return selectedEntry.index;
        }
        if (sourceMode === 'gamedata') {
            return loadedEntryIndex;   // only ever the entry actually loaded (null while loading)
        }
        return null;
    }, [sourceMode, selectedEntry, loadedEntryIndex]);

    const catalogForType = useMemo(
        () => catalog.filter(p => (p.type || '').toLowerCase().startsWith(playbookType === 'offensive' ? 'off' : 'def')),
        [catalog, playbookType]);
    const selectedCatalogItem = catalogForType.find(p => p.entryIndex === selectedPlaybookEntry) || null;

    // Save pending changes to GAMEDATA.dat (session copy)
    const handleSaveChanges = async () => {
        if (pendingChangeCount === 0 || currentEntryIndex === null) return;

        setSaving(true);
        setSaveError(null);
        setSaveSuccess(false);

        try {
            // Collect all changes into a flat array
            const changes = [];
            for (const [playId, slotChanges] of pendingRouteChanges) {
                for (const [slotIndex, change] of slotChanges) {
                    changes.push({
                        playId: playId,
                        slotIndex: slotIndex,
                        routePoints: change.routePoints
                    });
                }
            }

            const result = await playbookApi.updateRoutes(currentEntryIndex, changes);

            const rejected = result.rejectedSlots || [];
            if (result.success && rejected.length > 0) {
                // Partly saved: keep only the rejected routes pending and say why
                const isRejected = (playId, slotIndex) =>
                    rejected.some(r => r.playId === playId && r.slotIndex === slotIndex);
                const stillPending = new Map();
                for (const [playId, slotChanges] of pendingRouteChanges) {
                    const kept = new Map([...slotChanges].filter(([slotIndex]) => isRejected(playId, slotIndex)));
                    if (kept.size > 0) stillPending.set(playId, kept);
                }
                setPendingRouteChanges(stillPending);
                setSaveError((result.errors || []).join(' ') || 'Some routes were not saved');
                await checkGameDataStatus();
            } else if (result.success) {
                setSaveSuccess(true);
                setPendingRouteChanges(new Map());  // Clear pending changes
                // Refresh gamedata status to update session copy indicator
                await checkGameDataStatus();
                // Auto-hide success message after 3 seconds
                setTimeout(() => setSaveSuccess(false), 3000);
            } else {
                setSaveError(result.error || 'Failed to save changes');
            }
        } catch (err) {
            setSaveError(err.response?.data?.error || err.message || 'Failed to save changes');
        } finally {
            setSaving(false);
        }
    };

    // Discard pending changes (in-memory only)
    const handleDiscardChanges = () => {
        if (pendingChangeCount === 0) return;

        // Reload the playbook to reset visual state
        if (sourceMode === 'gamedata' && selectedTeam !== null) {
            loadTeamPlaybook(selectedTeam, playbookType);
        } else if (sourceMode === 'terf' && selectedEntry) {
            loadFromTerfEntry(selectedEntry.index);
        }

        setPendingRouteChanges(new Map());
    };

    // Download the GAMEDATA.dat file (modified or original)
    const handleDownloadGameData = async () => {
        try {
            let blob;
            let filename;
            if (gameDataSource.hasSessionCopy) {
                blob = await playbookApi.downloadGameData();
                filename = `${gameDataSource.fileName.replace('.dat', '')}-modified.dat`;
            } else {
                // Download original - fetch directly from the path
                const response = await fetch(`/api/playbook/gamedata/download-original`);
                if (!response.ok) throw new Error('Download failed');
                blob = await response.blob();
                filename = gameDataSource.fileName;
            }
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = filename;
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);

            // Show deployment guidance after download
            if (gameDataSource.hasSessionCopy) {
                setShowDeployGuide(true);
            }
        } catch (err) {
            setSaveError(err.message || 'Failed to download file');
        }
    };

    // Deploy modified GAMEDATA.dat directly to Documents folder
    const handleDeployToDocuments = async () => {
        try {
            setDeployResult(null);
            const result = await playbookApi.deployToDocuments();
            setDeployResult(result);
        } catch (err) {
            setDeployResult({ success: false, message: err.response?.data?.error || err.message || 'Deploy failed' });
        }
    };

    // Download the modified GAMEDATA.dat file (legacy, kept for compatibility)
    const handleDownloadModified = async () => {
        if (!gameDataSource.hasSessionCopy) return;
        await handleDownloadGameData();
    };

    // Discard session copy and revert to original GAMEDATA.dat
    const handleResetToOriginal = async () => {
        if (!gameDataSource.hasSessionCopy) return;

        if (!confirm('This will discard ALL changes and revert to the original GAMEDATA.dat. Continue?')) {
            return;
        }

        try {
            await playbookApi.resetGameData();
            // Clear all pending changes
            setPendingRouteChanges(new Map());
            // Clear current selection to force fresh load
            setSelectedSlot(null);
            setSelectedPlay(null);
            setPreviewRoute(null);

            await checkGameDataStatus();
            // Reload playbook to show original data
            if (sourceMode === 'gamedata' && selectedTeam !== null) {
                await loadTeamPlaybook(selectedTeam, playbookType);
            }
        } catch (err) {
            setSaveError(err.message || 'Failed to reset to original');
        }
    };

    // --- Inline editing handlers ---

    const handleSavePlayName = async (playId, newName) => {
        if (!currentEntryIndex && currentEntryIndex !== 0) return;
        try {
            await playbookApi.updatePlayFields(currentEntryIndex, [{ playId, name: newName }]);
            // Update local state
            setPlays(prev => prev.map(p => p.playId === playId ? { ...p, name: newName } : p));
            if (selectedPlay?.playId === playId) {
                setSelectedPlay(prev => ({ ...prev, name: newName }));
            }
            setEditingPlayName(null);
        } catch (err) {
            setSaveError(err.message || 'Failed to save play name');
        }
    };

    const handleSavePlayType = async (playId, newType) => {
        if (!currentEntryIndex && currentEntryIndex !== 0) return;
        try {
            await playbookApi.updatePlayFields(currentEntryIndex, [{ playId, playType: newType }]);
            setPlays(prev => prev.map(p => p.playId === playId ? { ...p, type: newType } : p));
            if (selectedPlay?.playId === playId) {
                setSelectedPlay(prev => ({ ...prev, type: newType }));
            }
            setEditingPlayType(null);
        } catch (err) {
            setSaveError(err.message || 'Failed to save play type');
        }
    };

    const handleSaveFormationName = async (formationId, newName) => {
        if (!currentEntryIndex && currentEntryIndex !== 0) return;
        try {
            await playbookApi.updateFormationFields(currentEntryIndex, [{ formationId, name: newName }]);
            setFormations(prev => prev.map(f => f.formationId === formationId ? { ...f, name: newName } : f));
            setEditingFormationName(null);
        } catch (err) {
            setSaveError(err.message || 'Failed to save formation name');
        }
    };

    // --- Import handlers ---

    const handleOpenImportPanel = async () => {
        try {
            const data = await playbookApi.getAllEntries();
            setAllEntries(data.entries || []);
            setShowImportPanel(true);
            setSelectedImportSlot(null);
            setImportFile(null);
            setImportError(null);
        } catch (err) {
            setSaveError(err.message || 'Failed to load entries');
        }
    };

    const handleImportPlaybook = async () => {
        if (selectedImportSlot === null || !importFile) return;
        setImporting(true);
        setImportError(null);
        try {
            await playbookApi.importEntry(selectedImportSlot, importFile);
            setShowImportPanel(false);
            setSaveSuccess(true);
            setTimeout(() => setSaveSuccess(false), 3000);
            // Refresh gamedata status
            await checkGameDataStatus();
            // Auto-validate the imported entry
            setValidating(true);
            try {
                const vResult = await playbookApi.validateEntry(selectedImportSlot);
                setValidationResult(vResult);
                setShowValidation(true);
            } catch { /* ignore validation errors on auto-validate */ }
            setValidating(false);
        } catch (err) {
            setImportError(err.message || 'Import failed');
        } finally {
            setImporting(false);
        }
    };

    // --- Validation handler ---

    const handleValidate = async () => {
        if (!currentEntryIndex && currentEntryIndex !== 0) return;
        setValidating(true);
        setValidationResult(null);
        try {
            const result = await playbookApi.validateEntry(currentEntryIndex);
            setValidationResult(result);
            setShowValidation(true);
        } catch (err) {
            setSaveError(err.message || 'Validation failed');
        } finally {
            setValidating(false);
        }
    };

    // Filter plays by formation and type
    const filteredPlays = useMemo(() => {
        let filtered = plays;

        if (selectedFormation) {
            filtered = filtered.filter(p => p.formationId === selectedFormation.formationId);
        }

        // Filter by play type (based on PLYT values from analysis)
        if (playTypeFilter === 'pass') {
            // Pass plays: 0x00-0x07, 0x0B-0x14, 0x21-0x22, 0x23-0x24, 0x26, 0x29-0x2A
            filtered = filtered.filter(p => {
                const t = p.type;
                return (t >= 0 && t <= 7) || (t >= 11 && t <= 20) ||
                       t === 33 || t === 34 || (t >= 35 && t <= 36) ||
                       t === 38 || (t >= 41 && t <= 42);
            });
        } else if (playTypeFilter === 'run') {
            // Run plays: everything else
            filtered = filtered.filter(p => {
                const t = p.type;
                return !((t >= 0 && t <= 7) || (t >= 11 && t <= 20) ||
                         t === 33 || t === 34 || (t >= 35 && t <= 36) ||
                         t === 38 || (t >= 41 && t <= 42));
            });
        }

        return filtered;
    }, [plays, selectedFormation, playTypeFilter]);

    // Get formation for selected play
    const selectedFormationData = useMemo(() => {
        if (!selectedPlay) return null;
        return formations.find(f => f.formationId === selectedPlay.formationId) ||
            { formationId: 0, name: 'Unknown Formation' };
    }, [selectedPlay, formations]);

    // Initial loading state
    if (loading && selectedTeam === null && !selectedEntry) {
        return (
            <div style={{ padding: '2rem', textAlign: 'center' }}>
                <p>Checking playbook availability...</p>
            </div>
        );
    }

    return (
        <div style={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
            {/* GAMEDATA Source Banner - Always visible at top when using gamedata mode */}
            {sourceMode === 'gamedata' && gameDataAvailable && gameDataSource.fileName && (
                <div
                    style={{
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        gap: '0.75rem',
                        padding: '0.75rem 1rem',
                        background: 'linear-gradient(135deg, rgba(168, 85, 247, 0.2), rgba(59, 130, 246, 0.2))',
                        borderBottom: '1px solid rgba(168, 85, 247, 0.3)',
                        fontSize: '0.85rem'
                    }}
                    title={`Full path: ${gameDataPath}`}
                >
                    <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem' }}>
                        <span style={{ fontSize: '1.1rem' }}>📦</span>
                        <span style={{ fontWeight: '600' }}>Playbook Source:</span>
                        <span style={{ fontWeight: '500' }}>{gameDataSource.fileName}</span>
                        {gameDataSource.directory && (
                            <span style={{
                                color: 'var(--text-muted)',
                                fontSize: '0.75rem',
                                padding: '0.125rem 0.5rem',
                                background: 'rgba(255,255,255,0.1)',
                                borderRadius: '3px'
                            }}>
                                {gameDataSource.directory}
                            </span>
                        )}
                        {gameDataSource.hasSessionCopy && (
                            <span style={{
                                background: 'rgba(234, 179, 8, 0.3)',
                                color: '#eab308',
                                padding: '0.2rem 0.6rem',
                                borderRadius: '4px',
                                fontSize: '0.75rem',
                                fontWeight: '600'
                            }}>
                                ● Modified
                            </span>
                        )}
                    </div>
                    <div style={{ display: 'flex', gap: '0.5rem' }}>
                        <button
                            onClick={handleDownloadGameData}
                            style={{
                                padding: '0.25rem 0.75rem',
                                borderRadius: '4px',
                                border: '1px solid var(--glass-border)',
                                background: 'transparent',
                                color: 'var(--text-color)',
                                cursor: 'pointer',
                                fontSize: '0.75rem'
                            }}
                            title={gameDataSource.hasSessionCopy ? 'Download modified file' : 'Download original file'}
                        >
                            {gameDataSource.hasSessionCopy ? 'Download Modified' : 'Download'}
                        </button>
                        <button
                            onClick={handleDeployToDocuments}
                            style={{
                                padding: '0.25rem 0.75rem',
                                borderRadius: '4px',
                                border: 'none',
                                background: 'var(--accent-color, #4a90d9)',
                                color: '#fff',
                                cursor: 'pointer',
                                fontSize: '0.75rem'
                            }}
                            title="Copy this file to Documents\Madden NFL 08\GAMEDATA.dat (where the game loads it), backing up the old one. Close Madden first."
                        >
                            Install to Game
                        </button>
                    </div>
                    {deployResult && (
                        <div style={{ width: '100%', marginTop: '0.35rem', fontSize: '0.75rem', color: deployResult.success ? '#22c55e' : '#ef4444' }}>
                            {deployResult.message || deployResult.error}
                        </div>
                    )}
                </div>
            )}

            {/* QuickBMS warning banner - shown when compressed entries exist but QuickBMS isn't available */}
            {sourceMode === 'gamedata' && gameDataAvailable && !quickBmsAvailable && (
                <div style={{
                    padding: '0.4rem 1rem',
                    background: 'rgba(234, 179, 8, 0.15)',
                    borderBottom: '1px solid rgba(234, 179, 8, 0.3)',
                    fontSize: '0.75rem',
                    color: '#eab308',
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem'
                }}>
                    <span style={{ fontWeight: '600' }}>QuickBMS not configured</span>
                    <span style={{ color: 'var(--text-muted)' }}>
                        — Compressed entries may not decompile correctly. Place QuickBMS in Madden-DAT-Decryptor/Quick-BMS-GUI/tools/
                    </span>
                </div>
            )}

            {/* Entry context info bar - shows what entry is being edited and its safety classification */}
            {sourceMode === 'gamedata' && selectedTeam !== null && currentEntryIndex !== null && (
                <div style={{
                    padding: '0.4rem 1rem',
                    background: 'rgba(74, 144, 217, 0.1)',
                    borderBottom: '1px solid rgba(74, 144, 217, 0.2)',
                    fontSize: '0.75rem',
                    color: 'var(--text-muted)',
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.75rem'
                }}>
                    <span>
                        Editing Entry {currentEntryIndex} ({TEAMS[selectedTeam]?.city} {TEAMS[selectedTeam]?.name} {playbookType === 'offensive' ? 'Offensive' : 'Defensive'})
                    </span>
                    <span style={{ opacity: 0.6 }}>|</span>
                    {currentEntryIndex >= 0 && currentEntryIndex <= 31 && (
                        <span style={{ color: '#eab308' }}>Team-specific slot</span>
                    )}
                    {currentEntryIndex >= 32 && currentEntryIndex <= 37 && (
                        <span style={{ color: '#22c55e' }}>Generic slot - safe for custom playbooks</span>
                    )}
                    {currentEntryIndex >= 40 && currentEntryIndex <= 71 && (
                        <span style={{ color: '#eab308' }}>Team-specific slot</span>
                    )}
                    {currentEntryIndex >= 72 && currentEntryIndex <= 78 && (
                        <span style={{ color: '#22c55e' }}>Generic slot - safe for custom playbooks</span>
                    )}
                    <span style={{ opacity: 0.6 }}>|</span>
                    <span style={{ fontStyle: 'italic' }}>Changes saved to playground copy</span>
                </div>
            )}

            {/* Header with Source/Team Selection */}
            <div style={{
                padding: '1rem',
                borderBottom: '1px solid var(--glass-border)',
                display: 'flex',
                flexDirection: 'column',
                gap: '1rem'
            }}>
                {/* Source indicator for TERF mode */}
                {sourceMode === 'terf' && selectedEntry && (
                    <div style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: '1rem',
                        padding: '0.5rem 1rem',
                        background: 'var(--accent-color-dim)',
                        borderRadius: '4px'
                    }}>
                        <span style={{ fontWeight: '500' }}>
                            Viewing from TERF: Entry #{selectedEntry.index}
                            {selectedEntry.teamName && ` - ${selectedEntry.teamName}`}
                            {selectedEntry.playbookType && ` (${selectedEntry.playbookType})`}
                        </span>
                        <button
                            className="btn btn-secondary"
                            style={{ fontSize: '0.8rem', padding: '0.25rem 0.5rem' }}
                            onClick={() => {
                                setSourceMode('gamedata');
                                setPlaybookData(null);
                                setPlays([]);
                                setFormations([]);
                                onClearEntry?.();
                            }}
                        >
                            Switch to Team Selection
                        </button>
                    </div>
                )}

                {/* Source indicator for standalone playbook file mode */}
                {sourceMode === 'file' && playbookFile && (
                    <div style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: '1rem',
                        padding: '0.5rem 1rem',
                        background: 'linear-gradient(135deg, rgba(34, 197, 94, 0.15), rgba(59, 130, 246, 0.15))',
                        border: '1px solid rgba(34, 197, 94, 0.3)',
                        borderRadius: '4px'
                    }}>
                        <span style={{ fontSize: '1rem' }}>📋</span>
                        <span style={{ fontWeight: '500' }}>
                            Standalone Playbook: {playbookFile.originalName}
                        </span>
                        {playbookFile.teamHint && (
                            <span style={{
                                padding: '0.125rem 0.5rem',
                                background: 'rgba(255,255,255,0.1)',
                                borderRadius: '3px',
                                fontSize: '0.75rem'
                            }}>
                                {playbookFile.teamHint}
                            </span>
                        )}
                        {playbookFile.playbookTypeHint && (
                            <span style={{
                                padding: '0.125rem 0.5rem',
                                background: 'rgba(255,255,255,0.1)',
                                borderRadius: '3px',
                                fontSize: '0.75rem',
                                textTransform: 'capitalize'
                            }}>
                                {playbookFile.playbookTypeHint}
                            </span>
                        )}
                        <button
                            className="btn btn-secondary"
                            style={{ fontSize: '0.8rem', padding: '0.25rem 0.5rem' }}
                            onClick={() => {
                                setSourceMode('gamedata');
                                setPlaybookData(null);
                                setPlays([]);
                                setFormations([]);
                                onClearPlaybookFile?.();
                            }}
                        >
                            Switch to Team Selection
                        </button>
                    </div>
                )}

                {/* Team Selection Row (for gamedata mode) */}
                {sourceMode === 'gamedata' && (
                    <div style={{ display: 'flex', gap: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
                        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                            <label style={{ fontWeight: '500' }}>Team:</label>
                            <select
                                value={selectedTeam ?? ''}
                                onChange={(e) => setSelectedTeam(e.target.value ? parseInt(e.target.value) : null)}
                                disabled={!gameDataAvailable}
                                style={{
                                    padding: '0.5rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'var(--surface-color)',
                                    color: 'var(--text-color)',
                                    minWidth: '180px'
                                }}
                            >
                                <option value="">Select a team...</option>
                                {TEAMS.map(team => (
                                    <option key={team.index} value={team.index}>
                                        {team.city} {team.name}
                                    </option>
                                ))}
                            </select>
                        </div>

                        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                            <label style={{ fontWeight: '500' }}>Type:</label>
                            <select
                                value={playbookType}
                                onChange={(e) => { setSelectedPlaybookEntry(null); setPlaybookType(e.target.value); }}
                                disabled={!gameDataAvailable || selectedTeam === null}
                                style={{
                                    padding: '0.5rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'var(--surface-color)',
                                    color: 'var(--text-color)'
                                }}
                            >
                            <option value="offensive">Offensive</option>
                            <option value="defensive">Defensive</option>
                        </select>
                    </div>

                    {catalogForType.length > 0 && (
                        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
                            <label style={{ fontWeight: '500' }}>Playbook:</label>
                            <select
                                value={selectedPlaybookEntry ?? ''}
                                onChange={(e) => setSelectedPlaybookEntry(e.target.value === '' ? null : parseInt(e.target.value))}
                                disabled={!gameDataAvailable}
                                title="Playbooks by their in-game names (DB_TEMPLATES PLAB). This decides which GAMEDATA entry you edit."
                                style={{
                                    padding: '0.5rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'var(--surface-color)',
                                    color: 'var(--text-color)',
                                    minWidth: '260px'
                                }}
                            >
                                <option value="">Select a playbook...</option>
                                {catalogForType.map(p => (
                                    <option key={p.entryIndex} value={p.entryIndex}>
                                        {p.name} (entry {p.entryIndex})
                                    </option>
                                ))}
                            </select>
                            {selectedCatalogItem && (
                                <span style={{ fontSize: '0.8rem', color: 'var(--text-muted, #9ca3af)' }}>
                                    {selectedCatalogItem.headCoaches?.length
                                        ? `Used in games by: ${selectedCatalogItem.headCoaches.join(', ')} — edits affect all of them`
                                        : 'Not any head coach\'s default; pick it by name (e.g. in Practice)'}
                                </span>
                            )}
                        </div>
                    )}

                    {!gameDataAvailable && (
                            <span style={{ color: 'var(--error-color)', fontSize: '0.9rem' }}>
                                GAMEDATA.dat not found at: {gameDataPath}
                            </span>
                        )}
                    </div>
                )}

                {/* Roster Status Banner */}
                {sourceMode === 'gamedata' && selectedTeam !== null && (
                    <div style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: '0.5rem',
                        padding: '0.5rem 1rem',
                        background: rosterLoaded ? 'var(--success-color-dim, rgba(34, 197, 94, 0.1))' : 'var(--warning-color-dim, rgba(234, 179, 8, 0.1))',
                        borderRadius: '4px',
                        fontSize: '0.85rem'
                    }}>
                        {rosterLoaded ? (
                            <>
                                <span style={{ color: 'var(--success-color, #22c55e)' }}>●</span>
                                <span>Roster loaded: {currentFile?.originalName || currentFile?.path || 'Unknown'}</span>
                                {depthChartData && (
                                    <span style={{ color: 'var(--text-muted)' }}>
                                        — Showing player names from depth chart
                                    </span>
                                )}
                            </>
                        ) : (
                            <>
                                <span style={{ color: 'var(--warning-color, #eab308)' }}>●</span>
                                <span>No roster loaded — showing generic positions.</span>
                                <span style={{ color: 'var(--text-muted)' }}>
                                    Load a .ros or .fra file to see player names.
                                </span>
                            </>
                        )}
                    </div>
                )}

                {/* Filter/View Controls Row */}
                {playbookData && (
                    <div style={{
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'center',
                        flexWrap: 'wrap',
                        gap: '1rem'
                    }}>
                        <div>
                            <h2 style={{ margin: 0 }}>
                                {sourceMode === 'terf' && selectedEntry
                                    ? `${selectedEntry.teamName || `Entry #${selectedEntry.index}`} - ${selectedEntry.playbookType || 'Playbook'}`
                                    : `${TEAMS[selectedTeam]?.city} ${TEAMS[selectedTeam]?.name} - ${playbookType === 'offensive' ? 'Offense' : 'Defense'}`
                                }
                            </h2>
                            <p style={{ margin: '0.5rem 0 0', color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                                {plays.length} plays | {formations.length} formations | {(playbookData.fileSize / 1024).toFixed(1)} KB
                            </p>
                        </div>

                        <div style={{ display: 'flex', gap: '1rem', alignItems: 'center' }}>
                            {/* Formation filter */}
                            <select
                                value={selectedFormation?.formationId || ''}
                                onChange={(e) => {
                                    const id = parseInt(e.target.value);
                                    setSelectedFormation(formations.find(f => f.formationId === id) || null);
                                }}
                                style={{
                                    padding: '0.5rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'var(--surface-color)',
                                    color: 'var(--text-color)'
                                }}
                            >
                                <option value="">All Formations</option>
                                {formations.map(f => (
                                    <option key={f.formationId} value={f.formationId}>
                                        {f.name}
                                    </option>
                                ))}
                            </select>

                            {/* Play type filter */}
                            <select
                                value={playTypeFilter}
                                onChange={(e) => setPlayTypeFilter(e.target.value)}
                                style={{
                                    padding: '0.5rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'var(--surface-color)',
                                    color: 'var(--text-color)'
                                }}
                            >
                                <option value="all">All Plays</option>
                                <option value="pass">Pass Plays</option>
                                <option value="run">Run Plays</option>
                            </select>

                            {/* View mode toggle */}
                            <div style={{ display: 'flex', gap: '0.5rem' }}>
                                <button
                                    className={`btn ${viewMode === 'grid' ? 'btn-primary' : 'btn-secondary'}`}
                                    onClick={() => setViewMode('grid')}
                                >
                                    Grid
                                </button>
                                <button
                                    className={`btn ${viewMode === 'detail' ? 'btn-primary' : 'btn-secondary'}`}
                                    onClick={() => setViewMode('detail')}
                                >
                                    Detail
                                </button>
                            </div>

                            {/* Validate button */}
                            {currentEntryIndex !== null && (
                                <button
                                    className="btn btn-secondary"
                                    onClick={handleValidate}
                                    disabled={validating}
                                    style={{ fontSize: '0.85rem' }}
                                >
                                    {validating ? 'Validating...' : 'Validate'}
                                </button>
                            )}

                            {/* Import button */}
                            {sourceMode === 'gamedata' && gameDataAvailable && (
                                <button
                                    className="btn btn-secondary"
                                    onClick={handleOpenImportPanel}
                                    style={{ fontSize: '0.85rem' }}
                                >
                                    Import Playbook
                                </button>
                            )}
                        </div>
                    </div>
                )}
            </div>

            {/* Content */}
            <div style={{ flex: 1, overflow: 'auto', display: 'flex' }}>
                {loading ? (
                    <div style={{ flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
                        <p>Loading playbook...</p>
                    </div>
                ) : error ? (
                    <div style={{ flex: 1, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: '1rem' }}>
                        <p style={{ color: 'var(--error-color)' }}>Error: {error}</p>
                        <button className="btn btn-secondary" onClick={() => loadTeamPlaybook(selectedTeam, playbookType)}>
                            Retry
                        </button>
                    </div>
                ) : !playbookData ? (
                    <div style={{ flex: 1, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', padding: '2rem' }}>
                        {!gameDataAvailable && currentWorkspace ? (
                            <PlaygroundFilePicker
                                filter="playbook"
                                onFileLoaded={handleWorkspaceFileLoaded}
                                label="Select Playbook Source"
                                currentWorkspace={currentWorkspace}
                            />
                        ) : (
                            <>
                                <h2>Playbook Browser</h2>
                                <p style={{ color: 'var(--text-muted)', textAlign: 'center', maxWidth: '500px' }}>
                                    Select a team from the dropdown above to view their playbook.
                                    <br /><br />
                                    Play diagrams are rendered from ARTL coordinate data stored in GAMEDATA.dat.
                                </p>
                                {!gameDataAvailable && (
                                    <p style={{ color: 'var(--error-color)', marginTop: '1rem', fontSize: '0.9rem' }}>
                                        Note: GAMEDATA.dat was not found. Make sure Madden 08 is installed and you have saved at least one franchise.
                                    </p>
                                )}
                            </>
                        )}
                    </div>
                ) : viewMode === 'grid' ? (
                    /* Grid view */
                    <div style={{ flex: 1, overflow: 'auto' }}>
                        {filteredPlays.length === 0 ? (
                            <div style={{ padding: '2rem', textAlign: 'center' }}>
                                <EmptyPlayDiagram message="No plays match the current filters" />
                            </div>
                        ) : (
                            <PlayDiagramGrid
                                plays={filteredPlays}
                                formations={formations}
                                columnsPerRow={3}
                                diagramWidth={250}
                                diagramHeight={180}
                                isOffense={playbookType === 'offensive'}
                                onSelectPlay={(play) => {
                                    setSelectedPlay(play);
                                    setViewMode('detail');
                                }}
                                selectedPlayId={selectedPlay?.playId}
                                createPlayerGetter={createPlayerGetter}
                                showPlayerNames={rosterLoaded && !!depthChartData}
                            />
                        )}
                    </div>
                ) : (
                    /* Detail view */
                    <div style={{ flex: 1, display: 'flex', overflow: 'hidden' }}>
                        {/* Play list sidebar */}
                        <div style={{
                            width: '220px',
                            borderRight: '1px solid var(--glass-border)',
                            overflow: 'auto',
                            flexShrink: 0
                        }}>
                            {filteredPlays.map(play => (
                                <div
                                    key={play.playId}
                                    onClick={() => {
                                        setSelectedPlay(play);
                                        setSelectedSlot(null);
                                        setPreviewRoute(null);
                                    }}
                                    style={{
                                        padding: '0.75rem 1rem',
                                        cursor: 'pointer',
                                        borderBottom: '1px solid var(--glass-border)',
                                        background: selectedPlay?.playId === play.playId
                                            ? 'var(--accent-color-dim)'
                                            : 'transparent'
                                    }}
                                >
                                    <div style={{ fontWeight: '500', display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                                        {play.name}
                                        {hasPendingChanges(play.playId) && (
                                            <span style={{ color: '#f59e0b', fontSize: '0.75rem' }} title="Unsaved changes">*</span>
                                        )}
                                    </div>
                                    <div style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                                        {play.slots?.filter(s => s.hasRoute).length || 0} routes
                                    </div>
                                </div>
                            ))}
                        </div>

                        {/* Main content area - diagram + details */}
                        <div style={{
                            flex: 1,
                            display: 'flex',
                            flexDirection: 'column',
                            alignItems: 'center',
                            padding: '1.5rem',
                            overflow: 'auto',
                            minWidth: 0
                        }}>
                            {selectedPlay ? (
                                <>
                                    {/* Field style selector */}
                                    <div style={{
                                        display: 'flex',
                                        alignItems: 'center',
                                        gap: '0.5rem',
                                        marginBottom: '0.75rem'
                                    }}>
                                        <label style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>Field:</label>
                                        <select
                                            value={fieldStyle}
                                            onChange={(e) => setFieldStyle(e.target.value)}
                                            style={{
                                                padding: '0.25rem 0.5rem',
                                                borderRadius: '4px',
                                                border: '1px solid var(--border-color)',
                                                background: '#1e1e2e',
                                                color: '#e0e0e0',
                                                fontSize: '0.8rem',
                                                cursor: 'pointer'
                                            }}
                                        >
                                            {Object.entries(FIELD_STYLES).map(([key, { label }]) => (
                                                <option key={key} value={key}>{label}</option>
                                            ))}
                                        </select>
                                    </div>

                                    {/* Play diagram with optional visual editor overlay */}
                                    <div style={{ position: 'relative', width: 533, height: 600 }}>
                                        <PlayDiagram
                                            play={(() => {
                                                // If previewing a route, create a modified play with preview route
                                                if (previewRoute && selectedSlot) {
                                                    const previewPoints = previewRoute.points.map(pt => ({
                                                        xOffset: pt.xOffset,
                                                        yOffset: pt.yOffset,
                                                        command: pt.command,
                                                        controlType: pt.controlU !== 0 || pt.controlV !== 0 ? 1 : 0,
                                                        controlU: pt.controlU || 0,
                                                        controlV: pt.controlV || 0
                                                    }));
                                                    return {
                                                        ...selectedPlay,
                                                        slots: selectedPlay.slots.map(s =>
                                                            s.slot === selectedSlot.slot
                                                                ? { ...s, hasRoute: true, routePoints: previewPoints }
                                                                : s
                                                        )
                                                    };
                                                }
                                                return selectedPlay;
                                            })()}
                                            formation={selectedFormationData}
                                            width={533}
                                            height={600}
                                            isOffense={playbookType === 'offensive'}
                                            showRoutes={!visualEditMode || selectedSlot === null}
                                            showNames={true}
                                            createPlayerGetter={createPlayerGetter}
                                            showPlayerNames={rosterLoaded && !!depthChartData}
                                            selectedSlot={selectedSlot?.slot}
                                            fieldStyle={fieldStyle}
                                            onSlotClick={(slot) => {
                                                if (selectedSlot?.slot === slot.slot) {
                                                    // Clicking same slot deselects
                                                    setSelectedSlot(null);
                                                    setPreviewRoute(null);
                                                } else {
                                                    setSelectedSlot(slot);
                                                    setPreviewRoute(null);
                                                }
                                            }}
                                        />
                                        {/* Visual route editor overlay */}
                                        {visualEditMode && selectedSlot && (
                                            <RouteVisualEditor
                                                slot={selectedSlot}
                                                routePoints={selectedSlot.routePoints || []}
                                                onUpdateRoute={handleRouteSelect}
                                                width={533}
                                                height={600}
                                                isOffense={playbookType === 'offensive'}
                                            />
                                        )}
                                    </div>

                                    {/* Play details - compact */}
                                    <div style={{
                                        marginTop: '1rem',
                                        padding: '0.75rem 1rem',
                                        background: 'var(--surface-color)',
                                        borderRadius: '8px',
                                        width: '100%',
                                        maxWidth: '533px'
                                    }}>
                                        <div style={{
                                            display: 'flex',
                                            justifyContent: 'space-between',
                                            alignItems: 'center',
                                            marginBottom: '0.5rem'
                                        }}>
                                            {/* Editable play name */}
                                            {editingPlayName?.playId === selectedPlay.playId ? (
                                                <input
                                                    autoFocus
                                                    value={editingPlayName.name}
                                                    onChange={(e) => setEditingPlayName({ ...editingPlayName, name: e.target.value })}
                                                    onBlur={() => {
                                                        if (editingPlayName.name.trim() && editingPlayName.name !== selectedPlay.name) {
                                                            handleSavePlayName(selectedPlay.playId, editingPlayName.name.trim());
                                                        } else {
                                                            setEditingPlayName(null);
                                                        }
                                                    }}
                                                    onKeyDown={(e) => {
                                                        if (e.key === 'Enter') {
                                                            if (editingPlayName.name.trim() && editingPlayName.name !== selectedPlay.name) {
                                                                handleSavePlayName(selectedPlay.playId, editingPlayName.name.trim());
                                                            } else {
                                                                setEditingPlayName(null);
                                                            }
                                                        } else if (e.key === 'Escape') {
                                                            setEditingPlayName(null);
                                                        }
                                                    }}
                                                    style={{
                                                        margin: 0,
                                                        fontSize: '1.1rem',
                                                        fontWeight: '600',
                                                        padding: '0.1rem 0.3rem',
                                                        border: '1px solid var(--accent-color, #4a90d9)',
                                                        borderRadius: '4px',
                                                        background: 'var(--surface-color)',
                                                        color: 'var(--text-color)',
                                                        width: '250px'
                                                    }}
                                                />
                                            ) : (
                                                <h3
                                                    style={{ margin: 0, fontSize: '1.1rem', cursor: 'pointer' }}
                                                    onDoubleClick={() => setEditingPlayName({ playId: selectedPlay.playId, name: selectedPlay.name })}
                                                    title="Double-click to edit play name"
                                                >
                                                    {selectedPlay.name}
                                                </h3>
                                            )}

                                            {/* Editable formation name */}
                                            {editingFormationName?.formationId === selectedFormationData?.formationId ? (
                                                <input
                                                    autoFocus
                                                    value={editingFormationName.name}
                                                    onChange={(e) => setEditingFormationName({ ...editingFormationName, name: e.target.value })}
                                                    onBlur={() => {
                                                        if (editingFormationName.name.trim() && editingFormationName.name !== selectedFormationData?.name) {
                                                            handleSaveFormationName(selectedFormationData.formationId, editingFormationName.name.trim());
                                                        } else {
                                                            setEditingFormationName(null);
                                                        }
                                                    }}
                                                    onKeyDown={(e) => {
                                                        if (e.key === 'Enter') {
                                                            if (editingFormationName.name.trim() && editingFormationName.name !== selectedFormationData?.name) {
                                                                handleSaveFormationName(selectedFormationData.formationId, editingFormationName.name.trim());
                                                            } else {
                                                                setEditingFormationName(null);
                                                            }
                                                        } else if (e.key === 'Escape') {
                                                            setEditingFormationName(null);
                                                        }
                                                    }}
                                                    style={{
                                                        fontSize: '0.8rem',
                                                        padding: '0.1rem 0.3rem',
                                                        border: '1px solid var(--accent-color, #4a90d9)',
                                                        borderRadius: '4px',
                                                        background: 'var(--surface-color)',
                                                        color: 'var(--text-muted)',
                                                        width: '180px'
                                                    }}
                                                />
                                            ) : (
                                                <span
                                                    style={{ fontSize: '0.8rem', color: 'var(--text-muted)', cursor: 'pointer' }}
                                                    onDoubleClick={() => selectedFormationData && setEditingFormationName({
                                                        formationId: selectedFormationData.formationId,
                                                        name: selectedFormationData.name
                                                    })}
                                                    title="Double-click to edit formation name"
                                                >
                                                    {selectedFormationData?.name || 'Unknown Formation'}
                                                </span>
                                            )}
                                        </div>
                                        <div style={{
                                            display: 'flex',
                                            gap: '1.5rem',
                                            fontSize: '0.8rem',
                                            color: 'var(--text-muted)',
                                            alignItems: 'center'
                                        }}>
                                            {/* Editable play type */}
                                            <span
                                                style={{ cursor: 'pointer' }}
                                                onClick={() => setEditingPlayType(
                                                    editingPlayType?.playId === selectedPlay.playId
                                                        ? null
                                                        : { playId: selectedPlay.playId, type: selectedPlay.type }
                                                )}
                                                title="Click to change play type"
                                            >
                                                Type: {editingPlayType?.playId === selectedPlay.playId ? (
                                                    <select
                                                        autoFocus
                                                        value={editingPlayType.type}
                                                        onChange={(e) => {
                                                            const newType = parseInt(e.target.value);
                                                            handleSavePlayType(selectedPlay.playId, newType);
                                                        }}
                                                        onBlur={() => setEditingPlayType(null)}
                                                        onClick={(e) => e.stopPropagation()}
                                                        style={{
                                                            fontSize: '0.8rem',
                                                            padding: '0.1rem',
                                                            background: 'var(--surface-color)',
                                                            color: 'var(--text-color)',
                                                            border: '1px solid var(--accent-color, #4a90d9)',
                                                            borderRadius: '3px'
                                                        }}
                                                    >
                                                        {Array.from({ length: 50 }, (_, i) => (
                                                            <option key={i} value={i}>{i}</option>
                                                        ))}
                                                    </select>
                                                ) : selectedPlay.type}
                                            </span>
                                            <span>ID: {selectedPlay.playId}</span>
                                            <span>Risk: {selectedPlay.risk}</span>
                                            {selectedPlay.motion ? <span>Motion</span> : null}
                                        </div>
                                    </div>

                                    {/* Player Roster Table */}
                                    <PlayRosterTable
                                        slots={selectedPlay.slots}
                                        createPlayerGetter={createPlayerGetter}
                                        isOffense={playbookType === 'offensive'}
                                        selectedSlot={selectedSlot?.slot}
                                        onSlotClick={(slot) => {
                                            if (selectedSlot?.slot === slot.slot) {
                                                setSelectedSlot(null);
                                                setPreviewRoute(null);
                                            } else {
                                                setSelectedSlot(slot);
                                                setPreviewRoute(null);
                                            }
                                        }}
                                    />

                                    {/* Slot selection hint */}
                                    {!selectedSlot && (
                                        <p style={{
                                            marginTop: '0.75rem',
                                            fontSize: '0.85rem',
                                            color: 'var(--text-muted)',
                                            textAlign: 'center'
                                        }}>
                                            Click a player in diagram or table to edit their route
                                        </p>
                                    )}
                                </>
                            ) : (
                                <EmptyPlayDiagram
                                    width={400}
                                    height={450}
                                    message="Select a play from the list"
                                />
                            )}
                        </div>

                        {/* Route Editor Panel - shows when slot is selected */}
                        {selectedSlot && selectedPlay && (
                            <div style={{
                                width: '420px',
                                borderLeft: '1px solid var(--glass-border)',
                                flexShrink: 0,
                                overflow: 'hidden'
                            }}>
                                <RouteSelectorPanel
                                    slot={selectedSlot}
                                    onSelectRoute={handleRouteSelect}
                                    onHoverRoute={setPreviewRoute}
                                    onClose={() => {
                                        setSelectedSlot(null);
                                        setPreviewRoute(null);
                                        setVisualEditMode(false);
                                    }}
                                    isOffense={playbookType === 'offensive'}
                                    onVisualModeChange={setVisualEditMode}
                                    fieldStyle={fieldStyle}
                                />
                            </div>
                        )}
                    </div>
                )}
            </div>

            {/* Validation Results Panel */}
            {showValidation && validationResult && (
                <div style={{
                    padding: '0.75rem 1rem',
                    borderTop: '1px solid var(--glass-border)',
                    background: validationResult.isValid
                        ? 'rgba(34, 197, 94, 0.05)'
                        : 'rgba(239, 68, 68, 0.05)',
                    maxHeight: '200px',
                    overflow: 'auto'
                }}>
                    <div style={{
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'center',
                        marginBottom: '0.5rem'
                    }}>
                        <div style={{ display: 'flex', gap: '1rem', alignItems: 'center' }}>
                            <span style={{ fontWeight: '600', fontSize: '0.9rem' }}>
                                {validationResult.isValid ? 'Validation Passed' : 'Validation Issues Found'}
                            </span>
                            {validationResult.errorCount > 0 && (
                                <span style={{
                                    background: 'rgba(239, 68, 68, 0.2)',
                                    color: '#ef4444',
                                    padding: '0.15rem 0.5rem',
                                    borderRadius: '4px',
                                    fontSize: '0.75rem',
                                    fontWeight: '600'
                                }}>
                                    {validationResult.errorCount} error{validationResult.errorCount > 1 ? 's' : ''}
                                </span>
                            )}
                            {validationResult.warningCount > 0 && (
                                <span style={{
                                    background: 'rgba(234, 179, 8, 0.2)',
                                    color: '#eab308',
                                    padding: '0.15rem 0.5rem',
                                    borderRadius: '4px',
                                    fontSize: '0.75rem',
                                    fontWeight: '600'
                                }}>
                                    {validationResult.warningCount} warning{validationResult.warningCount > 1 ? 's' : ''}
                                </span>
                            )}
                        </div>
                        <button
                            onClick={() => setShowValidation(false)}
                            style={{
                                background: 'transparent',
                                border: 'none',
                                color: 'var(--text-muted)',
                                cursor: 'pointer',
                                fontSize: '1rem',
                                padding: '0.25rem'
                            }}
                        >
                            x
                        </button>
                    </div>
                    {validationResult.issues?.length > 0 && (
                        <div style={{ fontSize: '0.8rem' }}>
                            {validationResult.issues.map((issue, i) => (
                                <div key={i} style={{
                                    padding: '0.25rem 0.5rem',
                                    borderLeft: `3px solid ${issue.severity === 'error' ? '#ef4444' : issue.severity === 'warning' ? '#eab308' : '#6b7280'}`,
                                    marginBottom: '0.25rem',
                                    background: 'rgba(255,255,255,0.02)'
                                }}>
                                    <span style={{
                                        color: issue.severity === 'error' ? '#ef4444' : issue.severity === 'warning' ? '#eab308' : '#6b7280',
                                        fontWeight: '500',
                                        textTransform: 'uppercase',
                                        fontSize: '0.7rem',
                                        marginRight: '0.5rem'
                                    }}>
                                        {issue.severity}
                                    </span>
                                    {issue.table && (
                                        <span style={{ color: 'var(--accent-color, #4a90d9)', marginRight: '0.5rem' }}>
                                            [{issue.table}{issue.recordIndex != null ? `[${issue.recordIndex}]` : ''}]
                                        </span>
                                    )}
                                    <span>{issue.message}</span>
                                </div>
                            ))}
                        </div>
                    )}
                </div>
            )}

            {/* Deployment Guidance Modal - shown after downloading modified file */}
            {showDeployGuide && (
                <div style={{
                    position: 'fixed',
                    inset: 0,
                    background: 'rgba(0,0,0,0.6)',
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    zIndex: 1000
                }}
                    onClick={() => setShowDeployGuide(false)}
                >
                    <div
                        style={{
                            background: 'var(--surface-color, #1e1e2e)',
                            border: '1px solid var(--glass-border)',
                            borderRadius: '8px',
                            padding: '1.5rem',
                            width: '550px',
                            display: 'flex',
                            flexDirection: 'column',
                            gap: '1rem'
                        }}
                        onClick={(e) => e.stopPropagation()}
                    >
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                            <h3 style={{ margin: 0 }}>Deploy to Game</h3>
                            <button
                                onClick={() => setShowDeployGuide(false)}
                                style={{
                                    background: 'transparent',
                                    border: 'none',
                                    color: 'var(--text-muted)',
                                    cursor: 'pointer',
                                    fontSize: '1.2rem'
                                }}
                            >
                                x
                            </button>
                        </div>

                        <div style={{
                            padding: '0.75rem',
                            background: 'rgba(74, 144, 217, 0.1)',
                            border: '1px solid rgba(74, 144, 217, 0.2)',
                            borderRadius: '6px',
                            fontSize: '0.85rem',
                            lineHeight: '1.5'
                        }}>
                            <p style={{ margin: '0 0 0.5rem 0', fontWeight: '600' }}>To use in-game:</p>
                            <p style={{ margin: '0 0 0.25rem 0' }}>
                                Copy the downloaded file to:<br/>
                                <code style={{
                                    background: 'rgba(255,255,255,0.1)',
                                    padding: '0.15rem 0.4rem',
                                    borderRadius: '3px',
                                    fontSize: '0.8rem'
                                }}>
                                    My Documents\Madden NFL 08\GAMEDATA.dat
                                </code>
                            </p>
                            <p style={{ margin: '0.5rem 0 0 0', color: 'var(--text-muted)', fontSize: '0.8rem' }}>
                                Do NOT copy to data0/ — the game reads from Documents first.
                            </p>
                        </div>

                        {/* Quick deploy button */}
                        <button
                            onClick={handleDeployToDocuments}
                            style={{
                                padding: '0.6rem 1rem',
                                borderRadius: '6px',
                                border: 'none',
                                background: 'var(--accent-color, #4a90d9)',
                                color: '#fff',
                                cursor: 'pointer',
                                fontSize: '0.85rem',
                                fontWeight: '500'
                            }}
                        >
                            Install to Game (Documents\Madden NFL 08)
                        </button>

                        {deployResult && (
                            <div style={{
                                padding: '0.5rem 0.75rem',
                                borderRadius: '4px',
                                fontSize: '0.8rem',
                                background: deployResult.success ? 'rgba(34, 197, 94, 0.15)' : 'rgba(239, 68, 68, 0.15)',
                                color: deployResult.success ? '#22c55e' : '#ef4444'
                            }}>
                                {deployResult.message}
                            </div>
                        )}

                        <div style={{
                            padding: '0.75rem',
                            background: 'rgba(234, 179, 8, 0.1)',
                            border: '1px solid rgba(234, 179, 8, 0.2)',
                            borderRadius: '6px',
                            fontSize: '0.8rem',
                            color: 'var(--text-muted)'
                        }}>
                            <p style={{ margin: '0 0 0.25rem 0', color: '#eab308', fontWeight: '500' }}>After importing custom playbooks:</p>
                            <p style={{ margin: 0 }}>
                                If you imported a custom playbook to a generic slot, assign it to teams via the Roster Editor
                                (TEAM table, TOFD/TOFO fields).
                            </p>
                        </div>

                        <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => { setShowDeployGuide(false); setDeployResult(null); }}
                            >
                                Close
                            </button>
                        </div>
                    </div>
                </div>
            )}

            {/* Import Playbook Modal */}
            {showImportPanel && (
                <div style={{
                    position: 'fixed',
                    inset: 0,
                    background: 'rgba(0,0,0,0.6)',
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    zIndex: 1000
                }}
                    onClick={() => setShowImportPanel(false)}
                >
                    <div
                        style={{
                            background: 'var(--surface-color, #1e1e2e)',
                            border: '1px solid var(--glass-border)',
                            borderRadius: '8px',
                            padding: '1.5rem',
                            width: '700px',
                            maxHeight: '80vh',
                            display: 'flex',
                            flexDirection: 'column',
                            gap: '1rem'
                        }}
                        onClick={(e) => e.stopPropagation()}
                    >
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                            <h3 style={{ margin: 0 }}>Import Playbook into GAMEDATA.dat</h3>
                            <button
                                onClick={() => setShowImportPanel(false)}
                                style={{
                                    background: 'transparent',
                                    border: 'none',
                                    color: 'var(--text-muted)',
                                    cursor: 'pointer',
                                    fontSize: '1.2rem'
                                }}
                            >
                                x
                            </button>
                        </div>

                        {/* File upload */}
                        <div style={{
                            padding: '0.75rem',
                            border: '1px dashed var(--glass-border)',
                            borderRadius: '6px',
                            textAlign: 'center'
                        }}>
                            <label style={{ cursor: 'pointer', display: 'block' }}>
                                <input
                                    type="file"
                                    accept=".db"
                                    style={{ display: 'none' }}
                                    onChange={(e) => setImportFile(e.target.files?.[0] || null)}
                                />
                                <span style={{ color: 'var(--accent-color, #4a90d9)', fontWeight: '500' }}>
                                    {importFile ? importFile.name : 'Click to select a .db playbook file'}
                                </span>
                            </label>
                        </div>

                        {/* Slot picker table */}
                        <div style={{ maxHeight: '400px', overflow: 'auto', border: '1px solid var(--glass-border)', borderRadius: '6px' }}>
                            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.8rem' }}>
                                <thead>
                                    <tr style={{ background: 'rgba(255,255,255,0.05)', position: 'sticky', top: 0 }}>
                                        <th style={{ padding: '0.5rem', textAlign: 'left' }}>#</th>
                                        <th style={{ padding: '0.5rem', textAlign: 'left' }}>Name</th>
                                        <th style={{ padding: '0.5rem', textAlign: 'left' }}>Type</th>
                                        <th style={{ padding: '0.5rem', textAlign: 'right' }}>Size</th>
                                        <th style={{ padding: '0.5rem', textAlign: 'left' }}>Compression</th>
                                        <th style={{ padding: '0.5rem', textAlign: 'left' }}>Safety</th>
                                    </tr>
                                </thead>
                                <tbody>
                                    {allEntries.filter(e => e.isValid).map(entry => {
                                        const isDisabled = entry.index >= 100;
                                        const rowColor = entry.isGenericSlot ? 'rgba(34, 197, 94, 0.1)'
                                            : entry.isTeamSpecific ? 'rgba(234, 179, 8, 0.06)'
                                            : 'transparent';
                                        const isSelected = selectedImportSlot === entry.index;
                                        return (
                                            <tr
                                                key={entry.index}
                                                onClick={() => !isDisabled && setSelectedImportSlot(entry.index)}
                                                style={{
                                                    cursor: isDisabled ? 'not-allowed' : 'pointer',
                                                    background: isSelected ? 'var(--accent-color-dim, rgba(74, 144, 217, 0.2))' : rowColor,
                                                    opacity: isDisabled ? 0.4 : 1,
                                                    borderBottom: '1px solid var(--glass-border)'
                                                }}
                                            >
                                                <td style={{ padding: '0.4rem 0.5rem' }}>{entry.index}</td>
                                                <td style={{ padding: '0.4rem 0.5rem' }}>{entry.name}</td>
                                                <td style={{ padding: '0.4rem 0.5rem' }}>{entry.type}</td>
                                                <td style={{ padding: '0.4rem 0.5rem', textAlign: 'right' }}>{(entry.size / 1024).toFixed(1)} KB</td>
                                                <td style={{ padding: '0.4rem 0.5rem' }}>
                                                    <span style={{
                                                        fontSize: '0.7rem',
                                                        color: entry.compressionStatus?.includes('failed') ? '#ef4444'
                                                            : entry.compressionStatus?.includes('QuickBMS') ? '#eab308'
                                                            : entry.compressionAlgo === 0 ? 'var(--text-muted)'
                                                            : '#22c55e'
                                                    }}>
                                                        {entry.compressionStatus || 'Unknown'}
                                                    </span>
                                                </td>
                                                <td style={{ padding: '0.4rem 0.5rem' }}>
                                                    {entry.isGenericSlot && (
                                                        <span style={{ color: '#22c55e', fontSize: '0.75rem' }}>Safe</span>
                                                    )}
                                                    {entry.isTeamSpecific && (
                                                        <span style={{ color: '#eab308', fontSize: '0.75rem' }}>Team slot</span>
                                                    )}
                                                </td>
                                            </tr>
                                        );
                                    })}
                                </tbody>
                            </table>
                        </div>

                        <p style={{ fontSize: '0.8rem', color: 'var(--text-muted)', margin: 0 }}>
                            Green rows are generic slots (safe targets). Yellow rows are team-specific (may require NZA reassignment in roster).
                        </p>

                        {importError && (
                            <p style={{ color: '#ef4444', fontSize: '0.85rem', margin: 0 }}>{importError}</p>
                        )}

                        {/* Import button */}
                        <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.75rem' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => setShowImportPanel(false)}
                            >
                                Cancel
                            </button>
                            <button
                                className="btn btn-primary"
                                disabled={selectedImportSlot === null || !importFile || importing}
                                onClick={handleImportPlaybook}
                                style={{ opacity: (selectedImportSlot === null || !importFile || importing) ? 0.5 : 1 }}
                            >
                                {importing ? 'Importing...' : `Import to Slot ${selectedImportSlot ?? '?'}`}
                            </button>
                        </div>
                    </div>
                </div>
            )}

            {/* Table info footer */}
            {playbookData && (
                <div style={{
                    padding: '0.5rem 1rem',
                    borderTop: '1px solid var(--glass-border)',
                    fontSize: '0.8rem',
                    color: 'var(--text-muted)',
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    gap: '1rem'
                }}>
                    <span style={{ flex: 1 }}>
                        Tables: {playbookData.tables?.map(t => `${t.name}(${t.recordCount})`).join(', ')}
                    </span>

                    {/* Save success message */}
                    {saveSuccess && (
                        <span style={{
                            background: 'var(--success-color-dim, rgba(34, 197, 94, 0.2))',
                            color: 'var(--success-color, #22c55e)',
                            padding: '0.25rem 0.75rem',
                            borderRadius: '4px',
                            fontSize: '0.75rem',
                            fontWeight: '500'
                        }}>
                            Changes saved successfully!
                        </span>
                    )}

                    {/* Save error message */}
                    {saveError && (
                        <span style={{
                            background: 'var(--error-color-dim, rgba(239, 68, 68, 0.2))',
                            color: 'var(--error-color, #ef4444)',
                            padding: '0.25rem 0.75rem',
                            borderRadius: '4px',
                            fontSize: '0.75rem',
                            fontWeight: '500'
                        }}>
                            Error: {saveError}
                        </span>
                    )}

                    {/* Pending changes indicator and buttons */}
                    {pendingChangeCount > 0 && (
                        <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem' }}>
                            <span style={{
                                background: 'var(--warning-color-dim, rgba(234, 179, 8, 0.2))',
                                color: 'var(--warning-color, #eab308)',
                                padding: '0.25rem 0.75rem',
                                borderRadius: '4px',
                                fontSize: '0.75rem',
                                fontWeight: '500'
                            }}>
                                {pendingChangeCount} unsaved change{pendingChangeCount > 1 ? 's' : ''}
                            </span>
                            <button
                                onClick={handleDiscardChanges}
                                disabled={saving}
                                style={{
                                    padding: '0.25rem 0.75rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'transparent',
                                    color: 'var(--text-color)',
                                    cursor: saving ? 'not-allowed' : 'pointer',
                                    fontSize: '0.75rem'
                                }}
                            >
                                Discard
                            </button>
                            <button
                                onClick={handleSaveChanges}
                                disabled={saving}
                                style={{
                                    padding: '0.25rem 0.75rem',
                                    borderRadius: '4px',
                                    border: 'none',
                                    background: saving ? 'var(--surface-color)' : 'var(--accent-color, #4a90d9)',
                                    color: '#fff',
                                    cursor: saving ? 'not-allowed' : 'pointer',
                                    fontSize: '0.75rem',
                                    fontWeight: '500'
                                }}
                            >
                                {saving ? 'Saving...' : 'Save Changes'}
                            </button>
                        </div>
                    )}

                    {/* Session copy action buttons (when session has modifications) */}
                    {gameDataSource.hasSessionCopy && (
                        <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                            <button
                                onClick={handleDownloadModified}
                                style={{
                                    padding: '0.25rem 0.75rem',
                                    borderRadius: '4px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'transparent',
                                    color: 'var(--text-color)',
                                    cursor: 'pointer',
                                    fontSize: '0.75rem'
                                }}
                                title="Download modified GAMEDATA.dat"
                            >
                                Download Modified
                            </button>
                            <button
                                onClick={handleResetToOriginal}
                                style={{
                                    padding: '0.25rem 0.75rem',
                                    borderRadius: '4px',
                                    border: '1px solid rgba(239, 68, 68, 0.3)',
                                    background: 'transparent',
                                    color: '#ef4444',
                                    cursor: 'pointer',
                                    fontSize: '0.75rem'
                                }}
                                title="Discard all changes and revert to original"
                            >
                                Reset
                            </button>
                        </div>
                    )}
                </div>
            )}

        </div>
    );
}

export default PlaybookBrowser;
