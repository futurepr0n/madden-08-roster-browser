import React, { useState } from 'react';
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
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
import { fileApi } from './api';
import './index.css';

function AppContent() {
    const [currentFile, setCurrentFile] = useState(null);
    const [selectedPlayer, setSelectedPlayer] = useState(null);
    const [refreshTrigger, setRefreshTrigger] = useState(0);

    const handleFileOpened = (path) => {
        setCurrentFile(path);
    };

    const handleCloseFile = async () => {
        try {
            await fileApi.close();
            setCurrentFile(null);
            setSelectedPlayer(null);
        } catch (e) { console.error(e); }
    };

    const handleSaveFile = async () => {
        try {
            await fileApi.save();
            alert("File saved successfully!");
        } catch (e) { alert("Error saving: " + e.message); }
    }

    return (
        <div style={{ height: '100vh', display: 'flex', flexDirection: 'column' }}>
            <header style={{
                padding: '1rem 2rem',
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
                    {currentFile && (
                        <span style={{ color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                            {currentFile}
                        </span>
                    )}
                </div>

                {currentFile && <Navigation />}

                {currentFile && (
                    <div style={{ display: 'flex', gap: '1rem' }}>
                        <button className="btn" onClick={handleSaveFile}>Save File</button>
                        <button className="btn btn-secondary" onClick={handleCloseFile}>Close File</button>
                    </div>
                )}
            </header>

            <main style={{ flex: 1, overflow: 'hidden', padding: '1rem' }}>
                {!currentFile ? (
                    <FileLoader onFileOpened={handleFileOpened} />
                ) : (
                    <Routes>
                        <Route path="/" element={<PlayerList key={refreshTrigger} onSelectPlayer={setSelectedPlayer} />} />
                        <Route path="/teams" element={<TeamBrowser />} />
                        <Route path="/stadiums" element={<Stadiums />} />
                        <Route path="/relocation" element={<Relocation />} />
                        <Route path="/trades" element={<TradeCenter />} />
                        <Route path="/free-agency" element={<FreeAgency />} />
                        <Route path="/depth-charts" element={<DepthCharts />} />
                        <Route path="/draft" element={<DraftBoard />} />
                        <Route path="/coaches" element={<CoachList />} />
                        <Route path="*" element={<Navigate to="/" replace />} />
                    </Routes>
                )}
            </main>

            {selectedPlayer && (
                <PlayerEditor
                    player={selectedPlayer}
                    onClose={() => setSelectedPlayer(null)}
                    onUpdate={() => setRefreshTrigger(c => c + 1)}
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
