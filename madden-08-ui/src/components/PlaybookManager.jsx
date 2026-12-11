import React, { useState, useEffect, useMemo, useRef } from 'react';
import { useNavigate } from 'react-router-dom';
import { playbookApi } from '../api';

/**
 * PlaybookManager - Comprehensive playbook entry management page
 *
 * Shows all 79 GAMEDATA.dat entries with actions:
 * - Download/Export any entry as .db file
 * - Replace/Import external .db file into a slot
 * - Copy one team's playbook to another slot
 * - Reset entry to original
 */
export function PlaybookManager({ onGameDataInfoChange }) {
    const navigate = useNavigate();
    const fileInputRef = useRef(null);

    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [entries, setEntries] = useState([]);
    const [gameDataStatus, setGameDataStatus] = useState(null);

    // Filter state
    const [typeFilter, setTypeFilter] = useState('all'); // 'all', 'offensive', 'defensive'

    // Action state
    const [actionInProgress, setActionInProgress] = useState(null); // entry index being acted on
    const [copyModalOpen, setCopyModalOpen] = useState(false);
    const [copySource, setCopySource] = useState(null);
    const [copyTarget, setCopyTarget] = useState(null);
    const [importTarget, setImportTarget] = useState(null);
    const [message, setMessage] = useState(null);

    useEffect(() => {
        loadData();
    }, []);

    const loadData = async () => {
        setLoading(true);
        setError(null);
        try {
            const [status, entriesData] = await Promise.all([
                playbookApi.getGameDataStatus(),
                playbookApi.getAllEntries()
            ]);
            setGameDataStatus(status);
            setEntries(entriesData.entries || []);

            if (onGameDataInfoChange) {
                onGameDataInfoChange({
                    fileName: status.fileName,
                    directory: status.directory,
                    hasSessionCopy: status.hasSessionCopy,
                    path: status.path
                });
            }
        } catch (err) {
            setError(err.message || 'Failed to load playbook data');
        } finally {
            setLoading(false);
        }
    };

    // Get display info for an entry (now uses data from API)
    const getEntryInfo = (entry) => {
        return {
            type: entry.type || 'Unknown',
            contentType: entry.contentType || 'Unknown',
            name: entry.name || `Entry ${entry.index}`,
            isPlaybook: entry.isValid && entry.contentType === 'TDB'
        };
    };

    // Filter entries
    const filteredEntries = useMemo(() => {
        if (typeFilter === 'all') return entries;
        return entries.filter(e => {
            if (typeFilter === 'offensive') return e.type?.includes('Offensive');
            if (typeFilter === 'defensive') return e.type?.includes('Defensive');
            if (typeFilter === 'playbook') return e.contentType === 'TDB';
            if (typeFilter === 'other') return e.contentType !== 'TDB';
            return true;
        });
    }, [entries, typeFilter]);

    // Count entries by type
    const counts = useMemo(() => ({
        all: entries.length,
        playbook: entries.filter(e => e.contentType === 'TDB').length,
        offensive: entries.filter(e => e.type?.includes('Offensive')).length,
        defensive: entries.filter(e => e.type?.includes('Defensive')).length,
        other: entries.filter(e => e.contentType !== 'TDB').length
    }), [entries]);

    // Handle download/export
    const handleExport = async (index) => {
        setActionInProgress(index);
        try {
            const blob = await playbookApi.exportEntry(index);
            const entry = entries.find(e => e.index === index);
            const safeName = (entry?.name || `entry_${index}`).replace(/[^a-zA-Z0-9_-]/g, '_');
            const ext = entry?.contentType === 'TDB' ? 'db' : 'bin';
            const filename = `${safeName}.${ext}`;

            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = filename;
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);

            setMessage({ type: 'success', text: `Downloaded ${filename}` });
        } catch (err) {
            setMessage({ type: 'error', text: err.message });
        } finally {
            setActionInProgress(null);
        }
    };

    // Handle copy (open modal)
    const handleCopyClick = (index) => {
        setCopySource(index);
        setCopyTarget(null);
        setCopyModalOpen(true);
    };

    // Execute copy
    const handleCopyExecute = async () => {
        if (copySource === null || copyTarget === null) return;

        setActionInProgress(copySource);
        setCopyModalOpen(false);
        try {
            await playbookApi.copyEntry(copySource, copyTarget);
            setMessage({ type: 'success', text: `Copied entry ${copySource} to ${copyTarget}` });
            await loadData(); // Refresh
        } catch (err) {
            setMessage({ type: 'error', text: err.message });
        } finally {
            setActionInProgress(null);
            setCopySource(null);
            setCopyTarget(null);
        }
    };

    // Handle reset
    const handleReset = async (index) => {
        if (!confirm(`Reset entry ${index} to original? This will discard any changes to this playbook.`)) {
            return;
        }

        setActionInProgress(index);
        try {
            await playbookApi.resetEntry(index);
            setMessage({ type: 'success', text: `Reset entry ${index} to original` });
            await loadData(); // Refresh
        } catch (err) {
            setMessage({ type: 'error', text: err.message });
        } finally {
            setActionInProgress(null);
        }
    };

    // Handle import (click to select file)
    const handleImportClick = (index) => {
        setImportTarget(index);
        fileInputRef.current?.click();
    };

    // Handle file selection for import
    const handleFileSelect = async (e) => {
        const file = e.target.files?.[0];
        e.target.value = ''; // Reset input

        if (!file || importTarget === null) return;

        if (!confirm(`Replace entry ${importTarget} with ${file.name}? This will overwrite the current playbook.`)) {
            setImportTarget(null);
            return;
        }

        setActionInProgress(importTarget);
        try {
            await playbookApi.importEntry(importTarget, file);
            setMessage({ type: 'success', text: `Imported ${file.name} to entry ${importTarget}` });
            await loadData(); // Refresh
        } catch (err) {
            setMessage({ type: 'error', text: err.message });
        } finally {
            setActionInProgress(null);
            setImportTarget(null);
        }
    };

    // Navigate to playbook browser for editing
    const handleEdit = (index) => {
        // Navigate to playbook with entry index
        navigate(`/playbook?entry=${index}`);
    };

    // Auto-clear messages
    useEffect(() => {
        if (message) {
            const timer = setTimeout(() => setMessage(null), 5000);
            return () => clearTimeout(timer);
        }
    }, [message]);

    if (loading) {
        return (
            <div style={{ padding: '2rem', textAlign: 'center' }}>
                <p>Loading playbook entries...</p>
            </div>
        );
    }

    if (error) {
        return (
            <div style={{ padding: '2rem', textAlign: 'center' }}>
                <p style={{ color: 'var(--error-color)' }}>Error: {error}</p>
                <button className="btn btn-secondary" onClick={loadData}>Retry</button>
            </div>
        );
    }

    return (
        <div style={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
            {/* Hidden file input for imports */}
            <input
                ref={fileInputRef}
                type="file"
                accept=".db"
                style={{ display: 'none' }}
                onChange={handleFileSelect}
            />

            {/* Header */}
            <div style={{
                padding: '1rem',
                borderBottom: '1px solid var(--glass-border)',
                background: 'linear-gradient(135deg, rgba(168, 85, 247, 0.1), rgba(59, 130, 246, 0.1))'
            }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem' }}>
                    <div>
                        <h2 style={{ margin: 0 }}>Playbook Manager</h2>
                        <p style={{ margin: '0.25rem 0 0', color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                            Manage all {entries.length} playbook entries in GAMEDATA.dat
                        </p>
                    </div>

                    {gameDataStatus && (
                        <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem' }}>
                            <span style={{ fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                                {gameDataStatus.directory}{gameDataStatus.fileName}
                            </span>
                            {gameDataStatus.hasSessionCopy && (
                                <span style={{
                                    background: 'rgba(234, 179, 8, 0.3)',
                                    color: '#eab308',
                                    padding: '0.2rem 0.6rem',
                                    borderRadius: '4px',
                                    fontSize: '0.75rem',
                                    fontWeight: '600'
                                }}>
                                    Modified
                                </span>
                            )}
                        </div>
                    )}
                </div>

                {/* Filters */}
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                    <button
                        className={`btn ${typeFilter === 'all' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setTypeFilter('all')}
                    >
                        All ({counts.all})
                    </button>
                    <button
                        className={`btn ${typeFilter === 'playbook' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setTypeFilter('playbook')}
                    >
                        Playbooks ({counts.playbook})
                    </button>
                    <button
                        className={`btn ${typeFilter === 'offensive' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setTypeFilter('offensive')}
                    >
                        Offensive ({counts.offensive})
                    </button>
                    <button
                        className={`btn ${typeFilter === 'defensive' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setTypeFilter('defensive')}
                    >
                        Defensive ({counts.defensive})
                    </button>
                    <button
                        className={`btn ${typeFilter === 'other' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setTypeFilter('other')}
                    >
                        Other ({counts.other})
                    </button>
                </div>
            </div>

            {/* Message Banner */}
            {message && (
                <div style={{
                    padding: '0.75rem 1rem',
                    background: message.type === 'success'
                        ? 'rgba(34, 197, 94, 0.2)'
                        : 'rgba(239, 68, 68, 0.2)',
                    color: message.type === 'success' ? '#22c55e' : '#ef4444',
                    borderBottom: '1px solid var(--glass-border)',
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center'
                }}>
                    <span>{message.text}</span>
                    <button
                        onClick={() => setMessage(null)}
                        style={{
                            background: 'none',
                            border: 'none',
                            color: 'inherit',
                            cursor: 'pointer',
                            fontSize: '1.2rem'
                        }}
                    >
                        x
                    </button>
                </div>
            )}

            {/* Entry Table */}
            <div style={{ flex: 1, overflow: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                    <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)', zIndex: 1 }}>
                        <tr>
                            <th style={thStyle}>#</th>
                            <th style={thStyle}>Content</th>
                            <th style={thStyle}>Type</th>
                            <th style={thStyle}>Name</th>
                            <th style={thStyle}>Size</th>
                            <th style={{ ...thStyle, textAlign: 'right' }}>Actions</th>
                        </tr>
                    </thead>
                    <tbody>
                        {filteredEntries.map(entry => {
                            const info = getEntryInfo(entry);
                            const isLoading = actionInProgress === entry.index;

                            return (
                                <tr
                                    key={entry.index}
                                    style={{
                                        borderBottom: '1px solid var(--glass-border)',
                                        opacity: isLoading ? 0.6 : 1,
                                        background: !info.isPlaybook ? 'rgba(128, 128, 128, 0.05)' : 'transparent'
                                    }}
                                >
                                    <td style={tdStyle}>
                                        <span style={{ fontFamily: 'monospace', fontSize: '0.85rem' }}>
                                            {entry.index.toString().padStart(3, '0')}
                                        </span>
                                    </td>
                                    <td style={tdStyle}>
                                        <span style={{
                                            padding: '0.15rem 0.4rem',
                                            borderRadius: '3px',
                                            fontSize: '0.7rem',
                                            fontWeight: '600',
                                            background: info.contentType === 'TDB'
                                                ? 'rgba(34, 197, 94, 0.2)'
                                                : info.contentType === 'MMAP'
                                                    ? 'rgba(168, 85, 247, 0.2)'
                                                    : info.contentType === 'Empty'
                                                        ? 'rgba(128, 128, 128, 0.1)'
                                                        : 'rgba(234, 179, 8, 0.2)',
                                            color: info.contentType === 'TDB'
                                                ? '#22c55e'
                                                : info.contentType === 'MMAP'
                                                    ? '#a855f7'
                                                    : info.contentType === 'Empty'
                                                        ? '#666'
                                                        : '#eab308'
                                        }}>
                                            {info.contentType}
                                        </span>
                                    </td>
                                    <td style={tdStyle}>
                                        <span style={{
                                            padding: '0.15rem 0.4rem',
                                            borderRadius: '3px',
                                            fontSize: '0.7rem',
                                            fontWeight: '600',
                                            background: info.type?.includes('Offensive')
                                                ? 'rgba(59, 130, 246, 0.2)'
                                                : info.type?.includes('Defensive')
                                                    ? 'rgba(239, 68, 68, 0.2)'
                                                    : 'rgba(128, 128, 128, 0.15)',
                                            color: info.type?.includes('Offensive')
                                                ? '#3b82f6'
                                                : info.type?.includes('Defensive')
                                                    ? '#ef4444'
                                                    : '#888'
                                        }}>
                                            {info.type}
                                        </span>
                                    </td>
                                    <td style={tdStyle}>
                                        <span style={{ fontWeight: '500' }}>{info.name}</span>
                                    </td>
                                    <td style={tdStyle}>
                                        <span style={{ fontFamily: 'monospace', fontSize: '0.85rem' }}>
                                            {entry.size === 0 ? '-' : entry.size < 1024
                                                ? `${entry.size}B`
                                                : `${(entry.size / 1024).toFixed(1)}KB`}
                                        </span>
                                    </td>
                                    <td style={{ ...tdStyle, textAlign: 'right' }}>
                                        <div style={{ display: 'flex', gap: '0.25rem', justifyContent: 'flex-end' }}>
                                            <button
                                                onClick={() => handleExport(entry.index)}
                                                disabled={isLoading || entry.size === 0}
                                                style={actionBtnStyle}
                                                title="Download entry data"
                                            >
                                                Export
                                            </button>
                                            <button
                                                onClick={() => handleCopyClick(entry.index)}
                                                disabled={isLoading || entry.size === 0}
                                                style={actionBtnStyle}
                                                title="Copy to another slot"
                                            >
                                                Copy To...
                                            </button>
                                            <button
                                                onClick={() => handleImportClick(entry.index)}
                                                disabled={isLoading}
                                                style={actionBtnStyle}
                                                title="Import file to replace"
                                            >
                                                Import
                                            </button>
                                            <button
                                                onClick={() => handleReset(entry.index)}
                                                disabled={isLoading}
                                                style={actionBtnStyle}
                                                title="Reset to original"
                                            >
                                                Reset
                                            </button>
                                            {info.isPlaybook && (
                                                <button
                                                    onClick={() => handleEdit(entry.index)}
                                                    disabled={isLoading}
                                                    style={{
                                                        ...actionBtnStyle,
                                                        background: 'var(--accent-color)',
                                                        color: '#fff'
                                                    }}
                                                    title="Open in Playbook Browser"
                                                >
                                                    Edit
                                                </button>
                                            )}
                                        </div>
                                    </td>
                                </tr>
                            );
                        })}
                    </tbody>
                </table>
            </div>

            {/* Copy Modal */}
            {copyModalOpen && (
                <div style={{
                    position: 'fixed',
                    top: 0,
                    left: 0,
                    right: 0,
                    bottom: 0,
                    background: 'rgba(0, 0, 0, 0.7)',
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    zIndex: 1000
                }}>
                    <div style={{
                        background: 'var(--surface-color)',
                        borderRadius: '8px',
                        padding: '1.5rem',
                        maxWidth: '500px',
                        width: '90%',
                        border: '1px solid var(--glass-border)'
                    }}>
                        <h3 style={{ margin: '0 0 1rem' }}>Copy Entry</h3>
                        <p style={{ marginBottom: '1rem', color: 'var(--text-muted)' }}>
                            Copy entry {copySource} ({entries.find(e => e.index === copySource)?.name || 'Unknown'}) to:
                        </p>

                        <select
                            value={copyTarget ?? ''}
                            onChange={(e) => setCopyTarget(e.target.value ? parseInt(e.target.value) : null)}
                            style={{
                                width: '100%',
                                padding: '0.5rem',
                                borderRadius: '4px',
                                border: '1px solid var(--glass-border)',
                                background: 'var(--bg-color)',
                                color: 'var(--text-color)',
                                marginBottom: '1rem'
                            }}
                        >
                            <option value="">Select target slot...</option>
                            {entries
                                .filter(e => e.index !== copySource)
                                .map(e => (
                                    <option key={e.index} value={e.index}>
                                        {e.index.toString().padStart(3, '0')} - {e.name} ({e.type})
                                    </option>
                                ))}
                        </select>

                        <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => {
                                    setCopyModalOpen(false);
                                    setCopySource(null);
                                    setCopyTarget(null);
                                }}
                            >
                                Cancel
                            </button>
                            <button
                                className="btn btn-primary"
                                onClick={handleCopyExecute}
                                disabled={copyTarget === null}
                            >
                                Copy
                            </button>
                        </div>
                    </div>
                </div>
            )}

            {/* Footer */}
            <div style={{
                padding: '0.5rem 1rem',
                borderTop: '1px solid var(--glass-border)',
                fontSize: '0.8rem',
                color: 'var(--text-muted)',
                display: 'flex',
                justifyContent: 'space-between'
            }}>
                <span>
                    Showing {filteredEntries.length} of {entries.length} entries
                </span>
                <span>
                    TDB = Playbook Database | MMAP = Texture | Defensive ~85-97KB | Offensive ~120-137KB
                </span>
            </div>
        </div>
    );
}

// Styles
const thStyle = {
    padding: '0.75rem 1rem',
    textAlign: 'left',
    fontWeight: '600',
    fontSize: '0.85rem',
    borderBottom: '2px solid var(--glass-border)'
};

const tdStyle = {
    padding: '0.5rem 1rem'
};

const actionBtnStyle = {
    padding: '0.25rem 0.5rem',
    borderRadius: '4px',
    border: '1px solid var(--glass-border)',
    background: 'transparent',
    color: 'var(--text-color)',
    cursor: 'pointer',
    fontSize: '0.75rem'
};

export default PlaybookManager;
