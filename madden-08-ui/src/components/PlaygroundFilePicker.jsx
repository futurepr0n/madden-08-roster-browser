import React, { useState, useEffect } from 'react';
import { workspaceApi } from '../api';

/**
 * PlaygroundFilePicker — Reusable dropdown for picking a file from the active workspace.
 *
 * Props:
 * - filter: "roster" | "playbook" | "terf" | "art" | "all"
 * - onFileLoaded: (result) => void — called after backend opens the file
 * - label: Display label for the dropdown
 * - currentWorkspace: Active workspace object (for context display)
 */
export function PlaygroundFilePicker({ filter = 'all', onFileLoaded, label = 'Select File', currentWorkspace }) {
    const [files, setFiles] = useState([]);
    const [loading, setLoading] = useState(false);
    const [opening, setOpening] = useState(false);
    const [error, setError] = useState(null);
    const [selectedFile, setSelectedFile] = useState('');

    useEffect(() => {
        const fetchFiles = async () => {
            try {
                setLoading(true);
                setError(null);
                const data = await workspaceApi.getFiles(filter);
                setFiles(data);
            } catch (err) {
                setError(err.response?.data?.error || err.message);
            } finally {
                setLoading(false);
            }
        };
        fetchFiles();
    }, [filter, currentWorkspace?.id]);

    const getAction = (fileType) => {
        switch (filter) {
            case 'roster': return 'roster';
            case 'playbook': return 'playbook';
            case 'terf': return 'terf';
            case 'art': return 'portraits'; // art files are loaded as TERF, portraits as portraits
            default:
                // Infer from file type
                if (fileType === 'roster' || fileType === 'roster-archive') return 'roster';
                if (fileType === 'playbook' || fileType === 'playbook-archive') return 'playbook';
                if (fileType === 'portraits') return 'portraits';
                return 'terf';
        }
    };

    const handleSelect = async (fileName) => {
        setSelectedFile(fileName);
        if (!fileName) return;

        const file = files.find(f => f.fileName === fileName);
        if (!file) return;

        setOpening(true);
        setError(null);

        try {
            const action = getAction(file.fileType);
            const result = await workspaceApi.openFile(fileName, action);
            if (onFileLoaded) {
                onFileLoaded(result);
            }
        } catch (err) {
            setError(err.response?.data?.error || err.message);
        } finally {
            setOpening(false);
        }
    };

    if (!currentWorkspace) {
        return (
            <div style={{
                display: 'flex',
                flexDirection: 'column',
                alignItems: 'center',
                justifyContent: 'center',
                height: '100%',
                padding: '2rem'
            }}>
                <div className="glass-panel" style={{
                    maxWidth: '500px',
                    width: '100%',
                    padding: '2.5rem',
                    textAlign: 'center'
                }}>
                    <h2 style={{ fontSize: '1.3rem', margin: '0 0 0.75rem 0' }}>No Workspace Active</h2>
                    <p style={{ color: 'var(--text-muted)', margin: 0, lineHeight: 1.5 }}>
                        Return to the home page to create or resume a workspace session.
                    </p>
                </div>
            </div>
        );
    }

    return (
        <div style={{
            display: 'flex',
            flexDirection: 'column',
            alignItems: 'center',
            justifyContent: 'center',
            height: '100%',
            padding: '2rem'
        }}>
            <div className="glass-panel" style={{
                maxWidth: '550px',
                width: '100%',
                padding: '2.5rem',
                textAlign: 'center'
            }}>
                <h2 style={{ fontSize: '1.3rem', margin: '0 0 0.5rem 0' }}>{label}</h2>
                <p style={{ color: 'var(--text-muted)', margin: '0 0 1.5rem 0', fontSize: '0.9rem' }}>
                    Pick a file from the workspace to load.
                </p>

                {error && (
                    <div style={{
                        padding: '0.5rem 0.75rem',
                        marginBottom: '1rem',
                        background: 'rgba(239, 68, 68, 0.15)',
                        border: '1px solid rgba(239, 68, 68, 0.3)',
                        borderRadius: '6px',
                        color: '#f87171',
                        fontSize: '0.85rem'
                    }}>
                        {error}
                    </div>
                )}

                {loading ? (
                    <p style={{ color: 'var(--text-muted)' }}>Loading files...</p>
                ) : files.length === 0 ? (
                    <p style={{ color: 'var(--text-muted)' }}>No matching files found in workspace.</p>
                ) : (
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
                        <select
                            value={selectedFile}
                            onChange={(e) => handleSelect(e.target.value)}
                            disabled={opening}
                            style={{
                                padding: '0.75rem 1rem',
                                borderRadius: '8px',
                                border: '1px solid var(--glass-border)',
                                background: 'var(--surface-color)',
                                color: 'var(--text-color)',
                                fontSize: '0.95rem',
                                cursor: opening ? 'wait' : 'pointer',
                                width: '100%'
                            }}
                        >
                            <option value="">-- Select a file --</option>
                            {files.map(f => (
                                <option key={f.fileName} value={f.fileName}>
                                    {f.displayLabel} ({f.sizeFormatted})
                                </option>
                            ))}
                        </select>

                        {opening && (
                            <p style={{ color: 'var(--accent-color)', fontSize: '0.9rem', margin: 0 }}>
                                Opening file...
                            </p>
                        )}
                    </div>
                )}
            </div>
        </div>
    );
}

export default PlaygroundFilePicker;
