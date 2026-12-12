import React, { useState, useRef, useCallback, useEffect } from 'react';
import { BrowserRouter, Routes, Route, Navigate, useNavigate, useLocation } from 'react-router-dom';
import { FileLoader } from './components/FileLoader';
import { PlayerList } from './components/PlayerList';
import { PlayerEditor } from './components/PlayerEditor';
import { Navigation } from './components/Navigation';
import { TeamBrowser } from './components/TeamBrowser';
import { Stadiums } from './components/Stadiums';
import { Relocation } from './components/Relocation';
import { TradeCenter } from './components/TradeCenter';
import { FreeAgency } from './components/FreeAgency';
import { DepthCharts } from './components/DepthCharts';
import { DraftBoard } from './components/DraftBoard';
import { CoachList } from './components/CoachEditor';
import { PlaybookBrowser } from './components/PlaybookBrowser';
import { PlaybookManager } from './components/PlaybookManager';
import { TerfExplorer } from './components/TerfExplorer';
import { LoadedFilesBar } from './components/LoadedFilesBar';
import { PlaygroundFilePicker } from './components/PlaygroundFilePicker';
import { fileApi, explorerApi, terfApi, playbookApi, workspaceApi, portraitApi } from './api';
import { TableExplorer } from './pages/TableExplorer';
import { FileAnalysis } from './pages/FileAnalysis';
import LogoExplorer from './components/LogoExplorer';
import DebugEntries from './components/DebugEntries';
import ImageEditor from './components/ImageEditor';
import { WorkspacePicker } from './components/WorkspacePicker';
import { WorkspaceInstallPanel } from './components/WorkspaceInstallPanel';
import { WorkspaceFiles } from './components/WorkspaceFiles';
import { GamepadPanel } from './components/GamepadPanel';
import { NeedsWorkspace } from './components/NeedsWorkspace';
import { GameSetup } from './components/GameSetup';
import { PackPanel } from './components/PackPanel';
import './index.css';

function AppContent() {
    const [currentFile, setCurrentFile] = useState(null); // { path, originalName }
    const [currentTerf, setCurrentTerf] = useState(null);
    const [selectedPlaybookEntry, setSelectedPlaybookEntry] = useState(null);
    const [selectedPlayer, setSelectedPlayer] = useState(null);
    const [refreshTrigger, setRefreshTrigger] = useState(0);
    const [uploadError, setUploadError] = useState(null);
    const [uploading, setUploading] = useState(false);
    const [gameDataInfo, setGameDataInfo] = useState(null);
    const [currentPlaybookFile, setCurrentPlaybookFile] = useState(null);
    const [currentArtFile, setCurrentArtFile] = useState(null);
    const [editingTerfEntry, setEditingTerfEntry] = useState(null);
    const [currentWorkspace, setCurrentWorkspace] = useState(null); // { id, source, fileCount, ... }
    const fileInputRef = useRef(null);
    const navigate = useNavigate();
    const location = useLocation();

    const activeTab = location.pathname.replace('/', '') || 'home';

    // No useEffect for cached state — clean slate every app start

    // Auto-load portraits from workspace after roster file is opened.
    // Deferred to a useEffect so it doesn't race with PlayerList's initial data fetch.
    useEffect(() => {
        if (!currentFile || !currentWorkspace || currentWorkspace.portraitsLoaded) return;

        let cancelled = false;
        const autoLoadPortraits = async () => {
            try {
                const status = await portraitApi.getStatus();
                if (status.loaded) {
                    if (!cancelled) setCurrentWorkspace(prev => prev ? ({ ...prev, portraitsLoaded: true }) : prev);
                    return;
                }

                const artFiles = await workspaceApi.getFiles('art');
                const portraitFile = artFiles.find(f =>
                    f.fileName.toUpperCase().includes('PLAYER_PORT')
                );
                if (portraitFile && !cancelled) {
                    await workspaceApi.openFile(portraitFile.fileName, 'portraits');
                    // Verify the backend actually loaded the file before marking loaded
                    const verify = await portraitApi.getStatus();
                    if (verify.loaded && !cancelled) {
                        console.log(`[Portraits] Auto-loaded: ${verify.entryCount} entries`);
                        setCurrentWorkspace(prev => prev ? ({ ...prev, portraitsLoaded: true }) : prev);
                    } else if (!cancelled) {
                        console.warn('[Portraits] openFile succeeded but status check says not loaded');
                    }
                }
            } catch (err) {
                console.warn('Auto-load portraits:', err);
            }
        };
        autoLoadPortraits();

        return () => { cancelled = true; };
    }, [currentFile, currentWorkspace?.id, currentWorkspace?.portraitsLoaded]);

    const handleFileOpened = (fileInfo) => {
        if (typeof fileInfo === 'string') {
            setCurrentFile({ path: fileInfo, originalName: 'MaddenFile.ros' });
        } else {
            setCurrentFile(fileInfo);
        }
    };

    const handleCloseFile = async () => {
        // Save / Discard / Cancel with the browser's two-button dialogs
        const save = window.confirm('Save your changes to this roster before closing?\n\nOK = Save    Cancel = more options');
        if (!save && !window.confirm('Discard all unsaved changes and close?\n\nOK = Discard    Cancel = keep the file open')) return;
        try {
            if (save) await fileApi.save();
            else await fileApi.reload();
            await fileApi.close();
            setCurrentFile(null);
            setSelectedPlayer(null);
        } catch (e) {
            console.error(e);
            alert("Error closing file: " + e.message);
        }
    };

    const handleDownloadAndClose = async () => {
        if (!currentFile) return;
        try {
            const blob = await explorerApi.download(currentFile.originalName);
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = currentFile.originalName || 'MaddenRoster.ros';
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);
            setCurrentFile(null);
            setSelectedPlayer(null);
        } catch (e) {
            alert("Error downloading file: " + e.message);
        }
    };

    const handleSaveFile = async () => {
        try {
            await fileApi.save();
            alert("File saved successfully!");
        } catch (e) { alert("Error saving: " + e.message); }
    };

    const handleClearPlaybookFile = async () => {
        try { await playbookApi.closeCurrentPlaybook(); } catch (e) {
            console.warn('Close playbook:', e.message);
        }
        setCurrentPlaybookFile(null);
        setSelectedPlaybookEntry(null);
    };

    const handleClearTerf = async () => {
        try {
            if (currentPlaybookFile) {
                try { await playbookApi.closeCurrentPlaybook(); } catch (e) {
                    console.warn('Close playbook during TERF clear:', e.message);
                }
            }
            await terfApi.clear();
            setCurrentTerf(null);
            setSelectedPlaybookEntry(null);
            setCurrentPlaybookFile(null);
        } catch (e) {
            alert("Error clearing TERF: " + e.message);
        }
    };

    const handleDownloadGameData = async () => {
        try {
            let blob;
            let fileName;

            if (gameDataInfo?.hasSessionCopy) {
                blob = await playbookApi.downloadGameData();
                fileName = `${gameDataInfo.fileName.replace('.dat', '')}-modified.dat`;
            } else {
                const res = await fetch('/api/playbook/gamedata/download-original');
                if (!res.ok) {
                    const err = await res.json();
                    throw new Error(err.error || 'Download failed');
                }
                blob = await res.blob();
                fileName = gameDataInfo?.fileName || 'GAMEDATA.dat';
            }

            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = fileName;
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);
        } catch (e) {
            alert("Error downloading GAMEDATA: " + e.message);
        }
    };

    const handleResetGameData = async () => {
        if (!confirm("This will discard all unsaved changes to GAMEDATA.dat. Continue?")) {
            return;
        }
        try {
            if (currentPlaybookFile) {
                try { await playbookApi.closeCurrentPlaybook(); } catch (e) {
                    console.warn('Close playbook during reset:', e.message);
                }
            }
            await playbookApi.resetGameData();
            const status = await playbookApi.getGameDataStatus();
            setGameDataInfo({
                fileName: status.fileName,
                directory: status.directory,
                hasSessionCopy: status.hasSessionCopy,
                path: status.path
            });
            setCurrentPlaybookFile(null);
            setSelectedPlaybookEntry(null);
        } catch (e) {
            alert("Error resetting GAMEDATA: " + e.message);
        }
    };

    const handleLoadFileClick = () => {
        navigate('/load');
    };

    // Close entire workspace — closes all files, resets all state
    const handleCloseWorkspace = async () => {
        try {
            await workspaceApi.deactivate();
        } catch (e) {
            console.warn('Deactivate workspace:', e.message);
        }
        setCurrentFile(null);
        setCurrentTerf(null);
        setCurrentPlaybookFile(null);
        setCurrentArtFile(null);
        setSelectedPlaybookEntry(null);
        setSelectedPlayer(null);
        setGameDataInfo(null);
        setEditingTerfEntry(null);
        setCurrentWorkspace(null);
        navigate('/');
    };

    // Workspace handler — only sets active workspace, no auto-loading
    const handleWorkspaceActivated = async (workspace) => {
        setCurrentWorkspace({
            id: workspace.id,
            source: workspace.source,
            description: workspace.description,
            fileCount: workspace.fileCount,
            totalSizeFormatted: workspace.totalSizeFormatted
        });
        // A workspace made "from a file" opens that file.
        const f = workspace.openOnStart;
        const lower = (f || '').toLowerCase();
        if (lower.endsWith('.ros') || lower.endsWith('.fra')) {
            try {
                const r = await workspaceApi.openFile(f, 'roster');
                setCurrentFile({ path: r.path, originalName: r.displayName || r.fileName });
            } catch (e) { console.warn('Open roster:', e.message); }
            navigate('/');
        } else if (lower.endsWith('gamedata.dat')) navigate('/playbook-manager');
        else if (f && !lower.endsWith('db_templates.dat')) navigate('/workspace-files');
        else navigate('/');
    };

    // Called from PlaygroundFilePicker when a roster file is opened
    const handleRosterFileOpened = (result) => {
        setCurrentFile({
            path: result.path,
            originalName: result.displayName || result.fileName
        });
    };

    // Called from PlaygroundFilePicker when a playbook file is opened
    const handlePlaybookFileOpened = (result) => {
        if (result.fileName === 'GAMEDATA.dat') {
            setGameDataInfo({
                fileName: 'GAMEDATA.dat',
                path: result.path,
                hasSessionCopy: false
            });
        } else {
            setCurrentPlaybookFile({
                path: result.path,
                originalName: result.displayName || result.fileName
            });
        }
    };

    // Called from PlaygroundFilePicker when a TERF file is opened
    const handleTerfFileOpened = async (result) => {
        // Load TERF via existing terfApi (which talks to TerfController)
        try {
            const terfResult = await terfApi.loadFromPath(result.path);
            setCurrentTerf(terfResult);
        } catch (e) {
            alert("Error loading TERF: " + e.message);
        }
    };

    const handleArtFileLoaded = (artFileInfo) => {
        setCurrentArtFile(artFileInfo);
    };

    const handleDownloadArtFile = async () => {
        if (!currentArtFile) return;
        try {
            const fileName = currentArtFile.isPlayground ? currentArtFile.fileName : currentArtFile.fileName.replace('.dat', '_playground.dat');
            const response = await fetch(`/api/files/playground/download/${encodeURIComponent(fileName)}`);
            if (!response.ok) throw new Error('Download failed');
            const blob = await response.blob();
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = currentArtFile.originalFileName || currentArtFile.fileName.replace('_playground', '');
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);
        } catch (e) {
            alert("Error downloading art file: " + e.message);
        }
    };

    const handleCloseArtFile = () => {
        setCurrentArtFile(null);
    };

    const handleResetArtFile = async () => {
        if (!currentArtFile) return;
        if (!confirm("This will discard all changes to the art file. Continue?")) return;
        try {
            const playgroundFileName = currentArtFile.isPlayground
                ? currentArtFile.fileName
                : currentArtFile.fileName.replace('.dat', '_playground.dat');
            await fetch(`/api/files/playground/delete/${encodeURIComponent(playgroundFileName)}`, { method: 'DELETE' });
            setCurrentArtFile(null);
        } catch (e) {
            console.error('Error resetting art file:', e);
            setCurrentArtFile(null);
        }
    };

    const handleEditTerfEntry = useCallback((entryInfo) => {
        setEditingTerfEntry({
            ...entryInfo,
            sourcePath: currentTerf?.path
        });
        if (entryInfo.openedIn === 'madden') {
            setCurrentFile(null);
        }
        setCurrentPlaybookFile(null);
        navigate('/explorer');
    }, [currentTerf, navigate]);

    const handleSaveTerfEntryBack = async () => {
        if (!editingTerfEntry) return;
        try {
            await terfApi.saveEntryBack(editingTerfEntry.index);
            setEditingTerfEntry(null);
            const current = await terfApi.getCurrent();
            if (current.loaded) setCurrentTerf(current);
            navigate('/terf');
        } catch (e) {
            alert("Error saving back to archive: " + e.message);
        }
    };

    const handleDiscardTerfEdit = async () => {
        if (!editingTerfEntry) return;
        try {
            await terfApi.discardEdit(editingTerfEntry.index);
        } catch (e) {
            console.warn('Discard edit:', e.message);
        }
        setEditingTerfEntry(null);
        navigate('/terf');
    };

    const handleFileInputChange = async (e) => {
        const file = e.target.files?.[0];
        if (!file) return;
        e.target.value = '';

        const MAX_SIZE = 50 * 1024 * 1024;
        const ROSTER_EXTS = ['.ros', '.fra', '.db'];
        const DAT_EXTS = ['.dat'];
        const fileExt = file.name.substring(file.name.lastIndexOf('.')).toLowerCase();

        if (file.size > MAX_SIZE) {
            setUploadError(`File is too large (${(file.size / 1024 / 1024).toFixed(2)}MB). Max size is 50MB.`);
            return;
        }

        const isRosterFile = ROSTER_EXTS.includes(fileExt);
        const isDatFile = DAT_EXTS.includes(fileExt);

        if (!isRosterFile && !isDatFile) {
            setUploadError(`Invalid file type "${fileExt}". Allowed: ${[...ROSTER_EXTS, ...DAT_EXTS].join(', ')}`);
            return;
        }

        setUploading(true);
        setUploadError(null);

        try {
            if (isRosterFile) {
                const result = await explorerApi.upload(file);
                const fileTypeInfo = await explorerApi.getFileType();

                if (fileTypeInfo.fileType === 'playbook') {
                    setCurrentPlaybookFile({
                        path: result.path,
                        originalName: file.name,
                        teamHint: fileTypeInfo.teamHint,
                        playbookTypeHint: fileTypeInfo.playbookTypeHint
                    });
                    navigate('/playbook');
                } else {
                    handleFileOpened(result);
                    setCurrentPlaybookFile(null);
                    navigate('/');
                }
            } else if (isDatFile) {
                const result = await terfApi.upload(file);
                setCurrentTerf(result);
                navigate('/terf');
            }
        } catch (err) {
            setUploadError(err.message || 'Failed to upload file');
        } finally {
            setUploading(false);
        }
    };

    // Wrapper for roster pages: show PlaygroundFilePicker if no file loaded
    const RosterPage = ({ component: Component, ...props }) => {
        if (!currentWorkspace) return <NeedsWorkspace what="roster editing" />;
        if (!currentFile) {
            return (
                <PlaygroundFilePicker
                    filter="roster"
                    onFileLoaded={handleRosterFileOpened}
                    label="Select Roster Source"
                    currentWorkspace={currentWorkspace}
                />
            );
        }
        return <Component currentFile={currentFile} {...props} />;
    };

    return (
        <div style={{ height: '100vh', display: 'flex', flexDirection: 'column' }}>
            <header style={{
                padding: '0.75rem 2rem',
                borderBottom: '1px solid var(--glass-border)',
                background: 'var(--surface-color)',
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                flexWrap: 'wrap',
                gap: '1rem'
            }}>
                <div style={{ display: 'flex', alignItems: 'center', gap: '1.5rem' }}>
                    <h1 style={{ margin: 0, fontSize: '1.25rem', fontWeight: 'bold' }}>Madden 08 Editor</h1>
                </div>

                <Navigation currentFile={currentFile} currentWorkspace={currentWorkspace} />

                <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center' }}>
                    <button
                        className="btn btn-primary"
                        onClick={handleLoadFileClick}
                    >
                        Load File
                    </button>
                </div>
            </header>

            {/* Loaded Files Status Bar */}
            <LoadedFilesBar
                currentFile={currentFile}
                currentTerf={currentTerf}
                currentPlaybookFile={currentPlaybookFile}
                currentArtFile={currentArtFile}
                editingTerfEntry={editingTerfEntry}
                gameDataInfo={gameDataInfo}
                currentWorkspace={currentWorkspace}
                activeTab={activeTab}
                onCloseFile={handleCloseFile}
                onSaveFile={handleSaveFile}
                onDownloadFile={handleDownloadAndClose}
                onClearTerf={handleClearTerf}
                onClearPlaybookFile={handleClearPlaybookFile}
                onDownloadGameData={handleDownloadGameData}
                onResetGameData={handleResetGameData}
                onDownloadArtFile={handleDownloadArtFile}
                onCloseArtFile={handleCloseArtFile}
                onResetArtFile={handleResetArtFile}
                onSaveTerfEntryBack={handleSaveTerfEntryBack}
                onDiscardTerfEdit={handleDiscardTerfEdit}
                onCloseWorkspace={handleCloseWorkspace}
            />

            <main style={{ flex: 1, overflow: 'hidden', padding: '1rem' }}>
                <Routes>
                    {/* Roster pages — show file picker if no roster loaded */}
                    <Route path="/" element={
                        !currentWorkspace ? (
                            <WorkspacePicker
                                onWorkspaceActivated={handleWorkspaceActivated}
                            />
                        ) : !currentFile ? (
                            <PlaygroundFilePicker
                                filter="roster"
                                onFileLoaded={handleRosterFileOpened}
                                label="Select Roster Source"
                                currentWorkspace={currentWorkspace}
                            />
                        ) : (
                            <PlayerList currentFile={currentFile} key={refreshTrigger} onSelectPlayer={setSelectedPlayer} portraitsLoaded={currentWorkspace?.portraitsLoaded} onFileError={() => { setCurrentFile(null); setSelectedPlayer(null); }} />
                        )
                    } />
                    <Route path="/teams" element={<RosterPage component={TeamBrowser} />} />
                    <Route path="/stadiums" element={<RosterPage component={Stadiums} />} />
                    <Route path="/relocation" element={<RosterPage component={Relocation} />} />
                    <Route path="/trades" element={<RosterPage component={TradeCenter} />} />
                    <Route path="/free-agency" element={<RosterPage component={FreeAgency} />} />
                    <Route path="/depth-charts" element={<RosterPage component={DepthCharts} />} />
                    <Route path="/draft" element={<RosterPage component={DraftBoard} />} />
                    <Route path="/coaches" element={<RosterPage component={CoachList} />} />

                    {/* Playbook pages */}
                    <Route path="/playbook" element={
                        <PlaybookBrowser
                            currentFile={currentFile}
                            playbookFile={currentPlaybookFile}
                            terfData={currentTerf}
                            selectedEntry={selectedPlaybookEntry}
                            onClearEntry={() => setSelectedPlaybookEntry(null)}
                            onClearPlaybookFile={handleClearPlaybookFile}
                            onGameDataInfoChange={setGameDataInfo}
                            currentWorkspace={currentWorkspace}
                            onPlaybookSourceLoaded={handlePlaybookFileOpened}
                        />
                    } />
                    <Route path="/playbook-manager" element={
                        <PlaybookManager onGameDataInfoChange={setGameDataInfo} />
                    } />

                    {/* TERF Explorer */}
                    <Route path="/terf" element={
                        <TerfExplorer
                            terfData={currentTerf}
                            onTerfLoaded={setCurrentTerf}
                            onTerfCleared={() => { setCurrentTerf(null); setSelectedPlaybookEntry(null); }}
                            onSelectPlaybook={(entry) => {
                                setSelectedPlaybookEntry(entry);
                                navigate('/playbook');
                            }}
                            onEditEntry={handleEditTerfEntry}
                            currentWorkspace={currentWorkspace}
                        />
                    } />

                    {/* Other pages */}
                    <Route path="/gamepad" element={<GamepadPanel currentWorkspace={currentWorkspace} />} />
                    <Route path="/workspace-files" element={<WorkspaceFiles currentWorkspace={currentWorkspace} />} />
                    <Route path="/setup" element={<GameSetup title="Game folders" />} />
                    <Route path="/install" element={<WorkspaceInstallPanel currentWorkspace={currentWorkspace} />} />
                    <Route path="/packs" element={<PackPanel currentWorkspace={currentWorkspace} />} />
                    <Route path="/explorer" element={<TableExplorer currentFile={currentFile} currentPlaybookFile={currentPlaybookFile} onFileLoaded={handleFileOpened} />} />
                    <Route path="/logos" element={<LogoExplorer currentArtFile={currentArtFile} onArtFileLoaded={handleArtFileLoaded} currentWorkspace={currentWorkspace} />} />
                    <Route path="/analysis" element={
                        <FileAnalysis
                            onFileLoaded={handleFileOpened}
                            onTerfLoaded={setCurrentTerf}
                            onPlaybookFileLoaded={setCurrentPlaybookFile}
                            currentWorkspace={currentWorkspace}
                        />
                    } />
                    <Route path="/debug-entries" element={<DebugEntries />} />
                    <Route path="/edit" element={<ImageEditor />} />
                    <Route path="/load" element={
                        !currentWorkspace ? (
                            <WorkspacePicker
                                onWorkspaceActivated={handleWorkspaceActivated}
                            />
                        ) : (
                            <PlaygroundFilePicker
                                filter="roster"
                                onFileLoaded={handleRosterFileOpened}
                                label="Select Roster Source"
                                currentWorkspace={currentWorkspace}
                            />
                        )
                    } />
                    <Route path="/upload" element={<Navigate to="/" replace />} />
                    <Route path="*" element={
                        currentWorkspace ? <Navigate to="/" replace /> : (
                            <WorkspacePicker
                                onWorkspaceActivated={handleWorkspaceActivated}
                            />
                        )
                    } />
                </Routes>
            </main>

            {selectedPlayer && (
                <PlayerEditor
                    player={selectedPlayer}
                    onClose={() => setSelectedPlayer(null)}
                    onUpdate={() => setRefreshTrigger(c => c + 1)}
                    portraitsLoaded={currentWorkspace?.portraitsLoaded}
                />
            )}
        </div>
    );
}

function App() {
    return (
        <BrowserRouter>
            <AppContent />
        </BrowserRouter>
    );
}

export default App;
