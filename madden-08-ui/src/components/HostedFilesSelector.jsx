import React, { useState, useEffect, useCallback } from 'react';
import { filesApi, playbookApi } from '../api';

// Use relative path to leverage Vite proxy (avoids CORS issues)
const API_BASE = '/api';

/**
 * HostedFilesSelector - Browse and select from available sample/hosted files
 *
 * Features:
 * - Lists all available sample files (roster, franchise, TERF archives)
 * - Groups files by type for easy navigation
 * - Shows file size and description
 * - Implements copy-on-write: original files are never modified
 * - Manages playground files (working copies)
 */
export function HostedFilesSelector({ onFileSelected, onTerfSelected, onArtFileSelected }) {
    const [files, setFiles] = useState([]);
    const [playgroundFiles, setPlaygroundFiles] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [loadingFile, setLoadingFile] = useState(null);
    const [filter, setFilter] = useState('all'); // 'all', 'roster', 'archive', 'playground'
    const [renamingFile, setRenamingFile] = useState(null);
    const [renameValue, setRenameValue] = useState('');

    const fetchAvailableFiles = useCallback(async () => {
        try {
            setLoading(true);
            const response = await fetch(`${API_BASE}/files/available`);
            if (!response.ok) throw new Error('Failed to fetch files');
            const data = await response.json();
            setFiles(data.files || []);
        } catch (err) {
            setError(err.message);
        } finally {
            setLoading(false);
        }
    }, []);

    const fetchPlaygroundFiles = useCallback(async () => {
        try {
            const data = await filesApi.playground.list();
            setPlaygroundFiles(data.files || []);
        } catch (err) {
            console.error('Failed to fetch playground files:', err);
        }
    }, []);

    const refreshAll = useCallback(async () => {
        await Promise.all([fetchAvailableFiles(), fetchPlaygroundFiles()]);
    }, [fetchAvailableFiles, fetchPlaygroundFiles]);

    useEffect(() => {
        refreshAll();
    }, [refreshAll]);

    const handleLoadFile = async (file) => {
        setLoadingFile(file.path);
        setError(null);

        try {
            // For art files (.dat files like FIELDART, LOGOS, etc.), navigate to Art Explorer
            if (file.isArtFile || file.fileType === 'art') {
                // Art files go to Art Explorer - pass the file info for loading
                if (onArtFileSelected) {
                    onArtFileSelected({
                        path: file.path,
                        name: file.name,
                        fileType: file.fileType
                    });
                }
            } else if (file.extension === '.dat') {
                // For TERF archives (GAMEDATA.dat etc.), use the TERF API
                const response = await fetch(`${API_BASE}/terf/load`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ path: file.path })
                });
                if (!response.ok) {
                    const err = await response.json();
                    throw new Error(err.error || 'Failed to load TERF');
                }
                const result = await response.json();

                // Also set the playbook API path for GAMEDATA files
                // This enables both TERF Explorer and Playbook Browser to use the file
                if (file.name.toLowerCase().includes('gamedata')) {
                    try {
                        await playbookApi.setGameDataPath(file.path);
                        console.log('Also set playbook gamedata path:', file.path);
                    } catch (err) {
                        console.warn('Failed to set playbook path (non-fatal):', err);
                    }
                }

                if (onTerfSelected) {
                    onTerfSelected(result);
                }
            } else {
                // For roster/franchise files, use the files API with copy-on-write
                const response = await fetch(`${API_BASE}/files/load`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ path: file.path })
                });
                if (!response.ok) {
                    const err = await response.json();
                    throw new Error(err.error || 'Failed to load file');
                }
                const result = await response.json();
                if (onFileSelected) {
                    onFileSelected({
                        path: result.path,
                        originalName: result.originalName
                    });
                }
            }
        } catch (err) {
            setError(err.message);
        } finally {
            setLoadingFile(null);
        }
    };

    // Handle loading a playground file
    const handleLoadPlaygroundFile = async (file) => {
        setLoadingFile(file.filePath);
        setError(null);

        try {
            if (file.isArtFile || file.fileType === 'art') {
                // Art files go to Art Explorer
                if (onArtFileSelected) {
                    onArtFileSelected({
                        path: file.filePath,
                        name: file.fileName,
                        fileType: file.fileType,
                        isPlayground: true
                    });
                }
            } else if (file.extension === '.dat') {
                // TERF archives
                const response = await fetch(`${API_BASE}/terf/load`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ path: file.filePath })
                });
                if (!response.ok) {
                    const err = await response.json();
                    throw new Error(err.error || 'Failed to load TERF');
                }
                const result = await response.json();

                // Also set the playbook API path for GAMEDATA files
                if (file.fileName?.toLowerCase().includes('gamedata')) {
                    try {
                        await playbookApi.setGameDataPath(file.filePath);
                        console.log('Also set playbook gamedata path (playground):', file.filePath);
                    } catch (err) {
                        console.warn('Failed to set playbook path (non-fatal):', err);
                    }
                }

                if (onTerfSelected) {
                    onTerfSelected(result);
                }
            } else {
                // Roster/franchise files
                if (onFileSelected) {
                    onFileSelected({
                        path: file.filePath,
                        originalName: file.originalName
                    });
                }
            }
        } catch (err) {
            setError(err.message);
        } finally {
            setLoadingFile(null);
        }
    };

    // Playground file management
    const handleRenameFile = async (file) => {
        if (!renameValue.trim()) {
            setRenamingFile(null);
            return;
        }
        try {
            await filesApi.playground.rename(file.fileName, renameValue.trim());
            setRenamingFile(null);
            setRenameValue('');
            await fetchPlaygroundFiles();
        } catch (err) {
            setError(err.response?.data?.error || 'Failed to rename file');
        }
    };

    const handleDeleteFile = async (file) => {
        if (!window.confirm(`Delete "${file.fileName}"? This cannot be undone.`)) {
            return;
        }
        try {
            await filesApi.playground.delete(file.fileName);
            await fetchPlaygroundFiles();
        } catch (err) {
            setError(err.response?.data?.error || 'Failed to delete file');
        }
    };

    const handleDuplicateFile = async (file) => {
        try {
            await filesApi.playground.duplicate(file.fileName);
            await fetchPlaygroundFiles();
        } catch (err) {
            setError(err.response?.data?.error || 'Failed to duplicate file');
        }
    };

    const handleDownloadFile = (file) => {
        window.open(filesApi.playground.download(file.fileName), '_blank');
    };

    // Group files by type
    const groupedFiles = files.reduce((acc, file) => {
        let group;
        if (file.fileType === 'roster' || file.fileType === 'franchise') {
            group = 'Roster & Franchise';
        } else if (file.fileType === 'art' || file.isArtFile) {
            group = 'Art Files (Logos, Textures)';
        } else if (file.fileType === 'archive') {
            group = 'TERF Archives (Playbooks)';
        } else if (file.fileType === 'database') {
            group = 'Database Files';
        } else {
            group = 'Other';
        }

        if (!acc[group]) acc[group] = [];
        acc[group].push(file);
        return acc;
    }, {});

    // Filter files - hide sample files when showing playground only
    const filteredGroups = filter === 'playground' ? [] : Object.entries(groupedFiles).filter(([group]) => {
        if (filter === 'all') return true;
        if (filter === 'roster') return group === 'Roster & Franchise' || group === 'Database Files';
        if (filter === 'archive') return group === 'TERF Archives (Playbooks)';
        if (filter === 'art') return group === 'Art Files (Logos, Textures)';
        return true;
    });

    // Show playground files when filter is 'all' or 'playground'
    const showPlayground = filter === 'all' || filter === 'playground';

    const getFileIcon = (file) => {
        if (file.isArtFile || file.fileType === 'art') return '🎨';
        switch (file.fileType) {
            case 'roster': return '👥';
            case 'franchise': return '🏟️';
            case 'archive': return '📦';
            case 'database': return '🗃️';
            default: return '📄';
        }
    };

    const getSourceBadge = (source) => {
        const styles = {
            samples: { bg: 'rgba(0, 150, 255, 0.2)', color: '#6cf' },
            project: { bg: 'rgba(150, 150, 0, 0.2)', color: '#ff0' },
            gamedata: { bg: 'rgba(0, 180, 0, 0.2)', color: '#6f6' },
            user: { bg: 'rgba(180, 0, 180, 0.2)', color: '#f6f' },
        };
        const style = styles[source] || { bg: 'rgba(100,100,100,0.2)', color: '#aaa' };

        const labels = {
            samples: 'Sample',
            project: 'Project',
            gamedata: 'Game Data',
            user: 'User',
        };

        return (
            <span style={{
                fontSize: '0.7rem',
                padding: '0.125rem 0.375rem',
                borderRadius: '4px',
                background: style.bg,
                color: style.color,
                marginLeft: '0.5rem'
            }}>
                {labels[source] || source}
            </span>
        );
    };

    // Format date as "Jan 16, 2011"
    const formatDate = (dateStr) => {
        if (!dateStr) return '';
        const date = new Date(dateStr);
        return date.toLocaleDateString('en-US', {
            month: 'short',
            day: 'numeric',
            year: 'numeric'
        });
    };

    if (loading) {
        return (
            <div style={{ padding: '2rem', textAlign: 'center' }}>
                <p style={{ color: 'var(--text-muted)' }}>Loading available files...</p>
            </div>
        );
    }

    return (
        <div style={{ padding: '1rem' }}>
            {/* Header */}
            <div style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                marginBottom: '1rem',
                flexWrap: 'wrap',
                gap: '0.5rem'
            }}>
                <h3 style={{ margin: 0 }}>Available Files</h3>
                <div style={{ display: 'flex', gap: '0.5rem' }}>
                    {['all', 'roster', 'art', 'archive', 'playground'].map(f => (
                        <button
                            key={f}
                            onClick={() => setFilter(f)}
                            className={filter === f ? 'btn btn-primary' : 'btn btn-secondary'}
                            style={{ fontSize: '0.8rem', padding: '0.25rem 0.75rem' }}
                        >
                            {f === 'all' ? 'All' : f === 'roster' ? 'Rosters' : f === 'art' ? 'Art' : f === 'archive' ? 'Playbooks' : 'Playground'}
                        </button>
                    ))}
                </div>
            </div>

            {error && (
                <div style={{
                    padding: '0.75rem',
                    marginBottom: '1rem',
                    background: 'rgba(200, 50, 50, 0.2)',
                    border: '1px solid rgba(200, 50, 50, 0.4)',
                    borderRadius: '4px',
                    color: '#f88'
                }}>
                    {error}
                </div>
            )}

            {files.length === 0 ? (
                <div style={{ textAlign: 'center', padding: '2rem', color: 'var(--text-muted)' }}>
                    <p>No sample files found.</p>
                    <p style={{ fontSize: '0.9rem' }}>
                        Place .ros, .fra, or .dat files in the samples directory.
                    </p>
                </div>
            ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: '1.5rem' }}>
                    {filteredGroups.map(([group, groupFiles]) => (
                        <div key={group}>
                            <h4 style={{
                                margin: '0 0 0.75rem 0',
                                color: 'var(--text-muted)',
                                fontSize: '0.85rem',
                                textTransform: 'uppercase',
                                letterSpacing: '0.05em'
                            }}>
                                {group} ({groupFiles.length})
                            </h4>
                            <div style={{
                                display: 'grid',
                                gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))',
                                gap: '0.75rem'
                            }}>
                                {groupFiles.map(file => (
                                    <div
                                        key={file.path}
                                        style={{
                                            padding: '0.75rem 1rem',
                                            borderRadius: '8px',
                                            border: '1px solid var(--glass-border)',
                                            background: 'var(--surface-color)',
                                            cursor: 'pointer',
                                            transition: 'all 0.15s ease',
                                            opacity: loadingFile === file.path ? 0.6 : 1
                                        }}
                                        onClick={() => !loadingFile && handleLoadFile(file)}
                                        onMouseEnter={e => e.currentTarget.style.borderColor = 'var(--accent-color)'}
                                        onMouseLeave={e => e.currentTarget.style.borderColor = 'var(--glass-border)'}
                                    >
                                        <div style={{
                                            display: 'flex',
                                            justifyContent: 'space-between',
                                            alignItems: 'flex-start'
                                        }}>
                                            <div style={{ flex: 1, minWidth: 0 }}>
                                                <div style={{
                                                    display: 'flex',
                                                    alignItems: 'center',
                                                    gap: '0.5rem',
                                                    marginBottom: '0.25rem'
                                                }}>
                                                    <span style={{ fontSize: '1.1rem' }}>{getFileIcon(file)}</span>
                                                    <span style={{
                                                        fontWeight: '600',
                                                        overflow: 'hidden',
                                                        textOverflow: 'ellipsis',
                                                        whiteSpace: 'nowrap'
                                                    }}>
                                                        {file.name}
                                                    </span>
                                                    {getSourceBadge(file.source)}
                                                </div>
                                                <div style={{
                                                    fontSize: '0.8rem',
                                                    color: 'var(--text-muted)',
                                                    marginBottom: '0.25rem'
                                                }}>
                                                    {file.description}
                                                </div>
                                                <div style={{
                                                    fontSize: '0.75rem',
                                                    color: 'var(--text-muted)',
                                                    opacity: 0.7
                                                }}>
                                                    {file.sizeFormatted}
                                                    {file.lastModified && (
                                                        <span style={{ marginLeft: '0.5rem' }}>
                                                            • {formatDate(file.lastModified)}
                                                        </span>
                                                    )}
                                                </div>
                                            </div>
                                            <button
                                                className="btn btn-primary"
                                                style={{
                                                    fontSize: '0.75rem',
                                                    padding: '0.25rem 0.5rem',
                                                    marginLeft: '0.5rem'
                                                }}
                                                onClick={(e) => {
                                                    e.stopPropagation();
                                                    handleLoadFile(file);
                                                }}
                                                disabled={!!loadingFile}
                                            >
                                                {loadingFile === file.path ? '...' : 'Load'}
                                            </button>
                                        </div>
                                    </div>
                                ))}
                            </div>
                        </div>
                    ))}
                </div>
            )}

            {/* Playground Files Section */}
            {showPlayground && playgroundFiles.length > 0 && (
                <div style={{ marginTop: filter === 'playground' ? 0 : '1.5rem' }}>
                    <div style={{
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'center',
                        marginBottom: '0.75rem'
                    }}>
                        <h4 style={{
                            margin: 0,
                            color: 'var(--accent-color)',
                            fontSize: '0.85rem',
                            textTransform: 'uppercase',
                            letterSpacing: '0.05em'
                        }}>
                            Playground Files ({playgroundFiles.length})
                        </h4>
                        <span style={{ fontSize: '0.75rem', color: 'var(--text-muted)' }}>
                            Working copies - editable
                        </span>
                    </div>
                    <div style={{
                        display: 'grid',
                        gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))',
                        gap: '0.75rem'
                    }}>
                        {playgroundFiles.map(file => (
                            <div
                                key={file.filePath}
                                style={{
                                    padding: '0.75rem 1rem',
                                    borderRadius: '8px',
                                    border: '1px solid var(--accent-color)',
                                    background: 'rgba(100, 150, 255, 0.05)',
                                    transition: 'all 0.15s ease',
                                    opacity: loadingFile === file.filePath ? 0.6 : 1
                                }}
                            >
                                {/* File info row */}
                                <div style={{
                                    display: 'flex',
                                    justifyContent: 'space-between',
                                    alignItems: 'flex-start',
                                    marginBottom: '0.5rem'
                                }}>
                                    <div style={{ flex: 1, minWidth: 0 }}>
                                        {renamingFile === file.fileName ? (
                                            <div style={{ display: 'flex', gap: '0.25rem' }}>
                                                <input
                                                    type="text"
                                                    value={renameValue}
                                                    onChange={(e) => setRenameValue(e.target.value)}
                                                    onKeyDown={(e) => {
                                                        if (e.key === 'Enter') handleRenameFile(file);
                                                        if (e.key === 'Escape') setRenamingFile(null);
                                                    }}
                                                    autoFocus
                                                    style={{
                                                        flex: 1,
                                                        padding: '0.25rem 0.5rem',
                                                        fontSize: '0.85rem',
                                                        background: 'var(--surface-color)',
                                                        border: '1px solid var(--glass-border)',
                                                        borderRadius: '4px',
                                                        color: 'var(--text-color)'
                                                    }}
                                                />
                                                <button
                                                    className="btn btn-primary"
                                                    style={{ fontSize: '0.7rem', padding: '0.2rem 0.4rem' }}
                                                    onClick={() => handleRenameFile(file)}
                                                >
                                                    Save
                                                </button>
                                                <button
                                                    className="btn btn-secondary"
                                                    style={{ fontSize: '0.7rem', padding: '0.2rem 0.4rem' }}
                                                    onClick={() => setRenamingFile(null)}
                                                >
                                                    Cancel
                                                </button>
                                            </div>
                                        ) : (
                                            <div style={{
                                                display: 'flex',
                                                alignItems: 'center',
                                                gap: '0.5rem'
                                            }}>
                                                <span style={{ fontSize: '1.1rem' }}>{getFileIcon(file)}</span>
                                                <span style={{
                                                    fontWeight: '600',
                                                    overflow: 'hidden',
                                                    textOverflow: 'ellipsis',
                                                    whiteSpace: 'nowrap'
                                                }}>
                                                    {file.fileName}
                                                </span>
                                                <span style={{
                                                    fontSize: '0.7rem',
                                                    padding: '0.125rem 0.375rem',
                                                    borderRadius: '4px',
                                                    background: 'rgba(100, 200, 100, 0.2)',
                                                    color: '#6f6'
                                                }}>
                                                    Working Copy
                                                </span>
                                            </div>
                                        )}
                                        <div style={{
                                            fontSize: '0.75rem',
                                            color: 'var(--text-muted)',
                                            marginTop: '0.25rem'
                                        }}>
                                            {file.sizeFormatted}
                                            <span style={{ marginLeft: '0.5rem' }}>
                                                • {formatDate(file.lastModified)}
                                            </span>
                                            {file.hasOriginalInSamples && (
                                                <span style={{ marginLeft: '0.5rem', opacity: 0.7 }}>
                                                    • from {file.originalName}
                                                </span>
                                            )}
                                        </div>
                                    </div>
                                </div>

                                {/* Action buttons row */}
                                <div style={{
                                    display: 'flex',
                                    gap: '0.5rem',
                                    flexWrap: 'wrap'
                                }}>
                                    <button
                                        className="btn btn-primary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => handleLoadPlaygroundFile(file)}
                                        disabled={!!loadingFile}
                                    >
                                        {loadingFile === file.filePath ? '...' : 'Load'}
                                    </button>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => {
                                            setRenamingFile(file.fileName);
                                            setRenameValue(file.fileName);
                                        }}
                                        title="Rename"
                                    >
                                        Rename
                                    </button>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => handleDuplicateFile(file)}
                                        title="Duplicate"
                                    >
                                        Duplicate
                                    </button>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => handleDownloadFile(file)}
                                        title="Download"
                                    >
                                        Download
                                    </button>
                                    <button
                                        className="btn btn-secondary"
                                        style={{
                                            fontSize: '0.75rem',
                                            padding: '0.25rem 0.5rem',
                                            color: '#f88'
                                        }}
                                        onClick={() => handleDeleteFile(file)}
                                        title="Delete"
                                    >
                                        Delete
                                    </button>
                                </div>
                            </div>
                        ))}
                    </div>
                </div>
            )}

            {/* Info footer */}
            <div style={{
                marginTop: '1.5rem',
                padding: '0.75rem',
                background: 'rgba(100, 150, 255, 0.1)',
                borderRadius: '4px',
                fontSize: '0.8rem',
                color: 'var(--text-muted)'
            }}>
                <strong>Samples:</strong> Template files (golden copies) - never modified directly.
                <br />
                <strong>Playground:</strong> Working copies created when you load a sample. Editable, renameable, downloadable.
            </div>
        </div>
    );
}

export default HostedFilesSelector;
