import React, { useState, useEffect, useMemo, useCallback } from 'react';
import { terfApi } from '../api';
import { TexturePreview } from './TexturePreview';

/**
 * TerfExplorer - Browse and extract entries from TERF archive (.dat) files
 *
 * Shows all entries in the archive with metadata about each:
 * - Size, compression status
 * - Whether it's a valid TDB file
 * - Content category (Roster, Playbook, Franchise, Settings, etc.)
 * - Playbook information (team, type)
 *
 * Props:
 * - terfData: Current TERF data from parent (centralized state)
 * - onTerfLoaded: Callback when a new TERF is loaded
 * - onTerfCleared: Callback when TERF is cleared
 * - onSelectPlaybook: Callback when a playbook entry is selected
 * - onEditEntry: Callback when "Edit Tables" is clicked on a TDB entry
 */
export function TerfExplorer({ terfData: propTerfData, onTerfLoaded, onTerfCleared,
    onSelectPlaybook, onEditEntry, currentWorkspace }) {
    const [loading, setLoading] = useState(false);
    const [classifying, setClassifying] = useState(false);
    const [error, setError] = useState(null);
    const [localTerfData, setLocalTerfData] = useState(null);
    const [filter, setFilter] = useState('all');
    const [selectedEntry, setSelectedEntry] = useState(null);
    const [editingIndex, setEditingIndex] = useState(null);
    const [dataFiles, setDataFiles] = useState(null);
    const [loadingDataFiles, setLoadingDataFiles] = useState(false);
    const [showFilePicker, setShowFilePicker] = useState(false);
    const [page, setPage] = useState(0);
    const [workspaceFiles, setWorkspaceFiles] = useState([]);
    const [loadingWsFiles, setLoadingWsFiles] = useState(false);
    const [selectedWsFile, setSelectedWsFile] = useState('');
    const PAGE_SIZE = 50;

    // Use prop data if provided, otherwise use local state
    const terfData = propTerfData || localTerfData;
    const setTerfData = (data) => {
        if (onTerfLoaded) {
            onTerfLoaded(data);
        } else {
            setLocalTerfData(data);
        }
    };

    // Check for already loaded TERF on mount (only if not using props)
    useEffect(() => {
        const checkCurrentTerf = async () => {
            try {
                const current = await terfApi.getCurrent();
                if (current.loaded) {
                    // Call the appropriate setter directly to avoid dependency issues
                    if (onTerfLoaded) {
                        onTerfLoaded(current);
                    } else {
                        setLocalTerfData(current);
                    }
                }
            } catch (err) {
                console.log('No TERF loaded:', err.message);
            }
        };

        if (!propTerfData) {
            checkCurrentTerf();
        }
    }, [propTerfData, onTerfLoaded]);

    // Auto-classify when TERF data loads and entries aren't classified yet
    useEffect(() => {
        const shouldClassify = terfData?.entries?.length > 0 &&
            terfData.entries.every(e => e.contentCategory === 'Unknown' || !e.contentCategory);

        if (shouldClassify && !classifying) {
            classifyEntries();
        }
    }, [terfData?.entries?.length]);

    // Fetch TERF-valid files from the active workspace
    useEffect(() => {
        if (!currentWorkspace) {
            setWorkspaceFiles([]);
            return;
        }
        let cancelled = false;
        const fetchWsFiles = async () => {
            setLoadingWsFiles(true);
            try {
                const data = await terfApi.getWorkspaceFiles();
                if (!cancelled) setWorkspaceFiles(data.files || []);
            } catch {
                if (!cancelled) setWorkspaceFiles([]);
            } finally {
                if (!cancelled) setLoadingWsFiles(false);
            }
        };
        fetchWsFiles();
        return () => { cancelled = true; };
    }, [currentWorkspace?.id]);

    // Clear loaded TERF when workspace is deactivated or deleted
    useEffect(() => {
        if (currentWorkspace) return;        // workspace is active — nothing to do
        if (!terfData) return;               // nothing loaded — nothing to clear
        terfApi.clear().catch(() => {});
        if (onTerfCleared) {
            onTerfCleared();
        } else {
            setLocalTerfData(null);
        }
        setSelectedEntry(null);
        setPage(0);
    }, [currentWorkspace]);

    const fetchDataFiles = useCallback(async () => {
        setLoadingDataFiles(true);
        try {
            const data = await terfApi.browseDataFiles();
            setDataFiles(data.files || []);
        } catch (err) {
            console.warn('Failed to fetch data files:', err.message);
        } finally {
            setLoadingDataFiles(false);
        }
    }, []);

    const loadDataFile = async (file) => {
        setLoading(true);
        setError(null);
        setPage(0);
        try {
            // Use lazy loading for large files (>50MB), full loading otherwise
            const isLarge = file.size > 50 * 1024 * 1024;
            const result = isLarge
                ? await terfApi.loadLazy(file.path)
                : await terfApi.loadFromPath(file.path);
            setTerfData({ ...result, originalName: file.name, lazyLoaded: isLarge });
            setShowFilePicker(false);
        } catch (err) {
            setError(err.message || 'Failed to load file');
        } finally {
            setLoading(false);
        }
    };

    const classifyEntries = async () => {
        setClassifying(true);
        try {
            const result = await terfApi.classify();
            if (result.success) {
                // Update the TERF data with classified entries
                const updatedData = { ...terfData, entries: result.entries, entryCount: result.entryCount };
                setTerfData(updatedData);
            }
        } catch (err) {
            console.warn('Classification failed:', err.message);
        } finally {
            setClassifying(false);
        }
    };

    const handleFileUpload = async (e) => {
        const file = e.target.files?.[0];
        if (!file) return;

        e.target.value = '';
        setLoading(true);
        setError(null);

        try {
            const result = await terfApi.upload(file);
            setTerfData(result);
        } catch (err) {
            setError(err.message || 'Failed to upload file');
        } finally {
            setLoading(false);
        }
    };

    const handleSelectEntry = async (entry) => {
        setSelectedEntry(entry);

        if (entry.isValidTdb && entry.isPlaybook && onSelectPlaybook) {
            onSelectPlaybook(entry);
        }
    };

    const handleDownloadEntry = async (entry) => {
        try {
            const filename = entry.teamName
                ? `${entry.teamName}_${entry.playbookType}.db`
                : `entry_${entry.index}.db`;
            const blob = await terfApi.downloadEntry(entry.index, filename);
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = filename;
            a.click();
            URL.revokeObjectURL(url);
        } catch (err) {
            setError('Download failed: ' + err.message);
        }
    };

    const handleEditEntry = async (entry) => {
        if (!onEditEntry) return;
        setEditingIndex(entry.index);
        setError(null);
        try {
            const result = await terfApi.loadEntryForEditing(entry.index);
            if (result.success) {
                onEditEntry({
                    index: entry.index,
                    contentCategory: result.contentCategory,
                    openedIn: result.openedIn,
                    tableCount: result.tableCount,
                    description: entry.description || entry.teamName || `Entry ${entry.index}`
                });
            }
        } catch (err) {
            setError('Failed to load entry for editing: ' + err.message);
        } finally {
            setEditingIndex(null);
        }
    };

    // Compute category counts from entries
    const categoryCounts = useMemo(() => {
        if (!terfData?.entries) return {};
        const counts = {};
        terfData.entries.forEach(e => {
            const cat = e.contentCategory || 'Unknown';
            counts[cat] = (counts[cat] || 0) + 1;
        });
        return counts;
    }, [terfData?.entries]);

    // Filter entries
    const filteredEntries = useMemo(() => {
        if (!terfData?.entries) return [];

        switch (filter) {
            case 'playbooks':
                return terfData.entries.filter(e => e.contentCategory === 'Playbook' || (e.isPlaybook && e.isValidTdb));
            case 'offensive':
                return terfData.entries.filter(e => e.isPlaybook && e.isValidTdb && e.playbookType === 'Offensive');
            case 'defensive':
                return terfData.entries.filter(e => e.isPlaybook && e.isValidTdb && e.playbookType === 'Defensive');
            case 'roster-franchise':
                return terfData.entries.filter(e => e.contentCategory === 'Roster' || e.contentCategory === 'Franchise');
            case 'settings-other':
                return terfData.entries.filter(e => ['Settings', 'Presentation', 'Schedule', 'Profile', 'Template'].includes(e.contentCategory));
            case 'valid':
                return terfData.entries.filter(e => e.isValidTdb);
            default:
                return terfData.entries;
        }
    }, [terfData, filter]);

    // Build dynamic filter options
    const filterOptions = useMemo(() => {
        if (!terfData?.entries) return [];

        const options = [
            { value: 'all', label: `All Entries (${terfData.entryCount})` }
        ];

        const rosterFranchiseCount = (categoryCounts['Roster'] || 0) + (categoryCounts['Franchise'] || 0);
        if (rosterFranchiseCount > 0) {
            options.push({ value: 'roster-franchise', label: `Roster/Franchise (${rosterFranchiseCount})` });
        }

        const playbookCount = categoryCounts['Playbook'] || terfData.entries.filter(e => e.isPlaybook && e.isValidTdb).length;
        if (playbookCount > 0) {
            options.push({ value: 'playbooks', label: `Playbooks (${playbookCount})` });
            const offCount = terfData.entries.filter(e => e.playbookType === 'Offensive' && e.isValidTdb).length;
            const defCount = terfData.entries.filter(e => e.playbookType === 'Defensive' && e.isValidTdb).length;
            if (offCount > 0) options.push({ value: 'offensive', label: `  Offensive (${offCount})` });
            if (defCount > 0) options.push({ value: 'defensive', label: `  Defensive (${defCount})` });
        }

        const settingsOtherCount = ['Settings', 'Presentation', 'Schedule', 'Profile', 'Template']
            .reduce((sum, cat) => sum + (categoryCounts[cat] || 0), 0);
        if (settingsOtherCount > 0) {
            options.push({ value: 'settings-other', label: `Settings/Other (${settingsOtherCount})` });
        }

        const validTdbCount = terfData.entries.filter(e => e.isValidTdb).length;
        if (validTdbCount > 0 && validTdbCount !== terfData.entryCount) {
            options.push({ value: 'valid', label: `All Valid TDB (${validTdbCount})` });
        }

        return options;
    }, [terfData, categoryCounts]);

    // Paginate filtered entries
    const totalPages = Math.ceil(filteredEntries.length / PAGE_SIZE);
    const paginatedEntries = filteredEntries.slice(page * PAGE_SIZE, (page + 1) * PAGE_SIZE);

    // Reset page when filter changes
    useEffect(() => { setPage(0); }, [filter]);

    // Category color mapping
    const getCategoryStyle = (category) => {
        switch (category) {
            case 'Roster': return { bg: 'rgba(34, 197, 94, 0.2)', color: '#4ade80' };
            case 'Franchise': return { bg: 'rgba(59, 130, 246, 0.2)', color: '#60a5fa' };
            case 'Playbook': return { bg: 'rgba(168, 85, 247, 0.2)', color: '#c084fc' };
            case 'Settings': return { bg: 'rgba(234, 179, 8, 0.2)', color: '#facc15' };
            case 'Presentation': return { bg: 'rgba(236, 72, 153, 0.2)', color: '#f472b6' };
            case 'Schedule': return { bg: 'rgba(20, 184, 166, 0.2)', color: '#2dd4bf' };
            case 'Profile': return { bg: 'rgba(249, 115, 22, 0.2)', color: '#fb923c' };
            case 'Template': return { bg: 'rgba(156, 163, 175, 0.2)', color: '#9ca3af' };
            case 'Texture': return { bg: 'rgba(139, 92, 246, 0.2)', color: '#a78bfa' };
            case 'Empty': return { bg: 'rgba(75, 85, 99, 0.2)', color: '#6b7280' };
            default: return { bg: 'rgba(107, 114, 128, 0.2)', color: '#9ca3af' };
        }
    };

    return (
        <div style={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
            {/* Header */}
            <div style={{
                padding: '1rem',
                borderBottom: '1px solid var(--glass-border)',
                display: 'flex',
                flexDirection: 'column',
                gap: '1rem'
            }}>
                {/* Workspace file dropdown */}
                {(workspaceFiles.length > 0 || loadingWsFiles) && (
                    <div>
                        <label style={{ display: 'block', marginBottom: '0.4rem', fontWeight: 'bold', fontSize: '0.85rem', opacity: 0.8 }}>
                            Workspace files
                        </label>
                        {loadingWsFiles ? (
                            <div style={{ opacity: 0.6, fontSize: '0.85rem' }}>Loading workspace files...</div>
                        ) : (
                            <select
                                value={selectedWsFile}
                                onChange={(e) => {
                                    const path = e.target.value;
                                    const file = workspaceFiles.find(f => f.fullPath === path);
                                    if (file) loadDataFile({ path: file.fullPath, name: file.fileName, size: file.size });
                                    setSelectedWsFile('');
                                }}
                                style={{
                                    width: '100%',
                                    padding: '0.5rem',
                                    background: 'var(--input-background, #1a1a2e)',
                                    color: 'var(--text-color)',
                                    border: '1px solid var(--glass-border)',
                                    borderRadius: '6px',
                                    fontSize: '0.9rem'
                                }}
                            >
                                <option value="" disabled>Select a file to load...</option>
                                {workspaceFiles.map(f => (
                                    <option key={f.fullPath} value={f.fullPath}>
                                        {f.displayLabel || f.fileName}
                                    </option>
                                ))}
                            </select>
                        )}
                    </div>
                )}
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '1rem' }}>
                    <h2 style={{ margin: 0 }}>TERF Archive Explorer</h2>

                    <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                        <div style={{ fontSize: '0.8rem', color: 'var(--text-secondary)', opacity: 0.7 }}>
                            Or load from path
                        </div>
                        <button
                            className="btn btn-primary"
                            onClick={() => {
                                if (!dataFiles) fetchDataFiles();
                                setShowFilePicker(!showFilePicker);
                            }}
                        >
                            Browse Data Files
                        </button>
                        <label
                            className="btn btn-secondary"
                            style={{ cursor: 'pointer' }}
                        >
                            Upload .dat
                            <input
                                type="file"
                                accept=".dat"
                                onChange={handleFileUpload}
                                style={{ display: 'none' }}
                            />
                        </label>
                        {terfData && (
                            <>
                                {!classifying && (
                                    <button
                                        className="btn btn-secondary"
                                        onClick={classifyEntries}
                                        title="Re-classify entries by probing TDB contents"
                                    >
                                        Classify
                                    </button>
                                )}
                                <button
                                    className="btn btn-secondary"
                                    onClick={async () => {
                                        try {
                                            await terfApi.clear();
                                            if (onTerfCleared) {
                                                onTerfCleared();
                                            } else {
                                                setLocalTerfData(null);
                                            }
                                            setSelectedEntry(null);
                                            setPage(0);
                                        } catch (err) {
                                            setError('Failed to clear: ' + err.message);
                                        }
                                    }}
                                >
                                    Clear
                                </button>
                            </>
                        )}
                    </div>
                </div>

                {terfData && (
                    <div style={{ display: 'flex', gap: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
                        <span style={{ color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                            Loaded: {terfData.originalName || terfData.path?.split(/[/\\]/).pop()}
                            {' | '}{terfData.entryCount} entries
                            {classifying && ' | Classifying...'}
                        </span>

                        <select
                            value={filter}
                            onChange={(e) => setFilter(e.target.value)}
                            style={{
                                padding: '0.5rem',
                                borderRadius: '4px',
                                border: '1px solid var(--glass-border)',
                                background: 'var(--surface-color)',
                                color: 'var(--text-color)'
                            }}
                        >
                            {filterOptions.map(opt => (
                                <option key={opt.value} value={opt.value}>{opt.label}</option>
                            ))}
                        </select>
                    </div>
                )}
            </div>

            {/* File Picker Dropdown */}
            {showFilePicker && (
                <div style={{
                    padding: '0.75rem 1rem',
                    borderBottom: '1px solid var(--glass-border)',
                    background: 'rgba(100, 150, 255, 0.05)',
                    maxHeight: '300px',
                    overflow: 'auto'
                }}>
                    {loadingDataFiles ? (
                        <p style={{ color: 'var(--text-muted)', margin: 0 }}>Loading available files...</p>
                    ) : dataFiles?.length > 0 ? (
                        <div>
                            {['original', 'modded'].map(source => {
                                const sourceFiles = dataFiles.filter(f => f.source === source);
                                if (sourceFiles.length === 0) return null;
                                return (
                                    <div key={source} style={{ marginBottom: '0.5rem' }}>
                                        <div style={{
                                            fontSize: '0.75rem',
                                            textTransform: 'uppercase',
                                            color: 'var(--text-muted)',
                                            marginBottom: '0.25rem',
                                            fontWeight: '600'
                                        }}>
                                            {source} ({sourceFiles.length} files)
                                        </div>
                                        <div style={{
                                            display: 'grid',
                                            gridTemplateColumns: 'repeat(auto-fill, minmax(240px, 1fr))',
                                            gap: '0.375rem'
                                        }}>
                                            {sourceFiles.map(file => (
                                                <button
                                                    key={file.path}
                                                    className="btn btn-secondary"
                                                    style={{
                                                        fontSize: '0.8rem',
                                                        padding: '0.375rem 0.625rem',
                                                        textAlign: 'left',
                                                        display: 'flex',
                                                        justifyContent: 'space-between',
                                                        gap: '0.5rem'
                                                    }}
                                                    onClick={() => loadDataFile(file)}
                                                    disabled={loading}
                                                >
                                                    <span style={{
                                                        overflow: 'hidden',
                                                        textOverflow: 'ellipsis',
                                                        whiteSpace: 'nowrap'
                                                    }}>
                                                        {file.name}
                                                    </span>
                                                    <span style={{ color: 'var(--text-muted)', flexShrink: 0 }}>
                                                        {file.sizeFormatted}
                                                    </span>
                                                </button>
                                            ))}
                                        </div>
                                    </div>
                                );
                            })}
                        </div>
                    ) : (
                        <p style={{ color: 'var(--text-muted)', margin: 0 }}>No .dat files found in samples directory.</p>
                    )}
                </div>
            )}

            {/* Content */}
            <div style={{ flex: 1, overflow: 'auto', padding: '1rem' }}>
                {loading ? (
                    <div style={{ textAlign: 'center', padding: '2rem' }}>
                        <p>Loading...</p>
                    </div>
                ) : error ? (
                    <div style={{ textAlign: 'center', padding: '2rem' }}>
                        <p style={{ color: 'var(--error-color)' }}>{error}</p>
                        <button className="btn btn-secondary" onClick={() => setError(null)} style={{ marginTop: '0.5rem' }}>
                            Dismiss
                        </button>
                    </div>
                ) : !terfData ? (
                    <div style={{ textAlign: 'center', padding: '2rem' }}>
                        <h3>No TERF Archive Loaded</h3>
                        <p style={{ color: 'var(--text-muted)', marginBottom: '1rem' }}>
                            Click "Browse Data Files" to select from available .dat files, or upload your own.
                        </p>
                        <p style={{ color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                            Supports GAMEDATA.dat (playbooks), DB_TEMPLATES.dat (rosters), UIS_LIB_PLAYER_PORT.dat (portraits), and all other TERF archives.
                        </p>
                        <button
                            className="btn btn-primary"
                            style={{ marginTop: '1rem' }}
                            onClick={() => {
                                if (!dataFiles) fetchDataFiles();
                                setShowFilePicker(true);
                            }}
                        >
                            Browse Data Files
                        </button>
                    </div>
                ) : (
                    <div>
                        {/* Pagination controls (top) */}
                        {totalPages > 1 && (
                            <div style={{
                                display: 'flex',
                                justifyContent: 'space-between',
                                alignItems: 'center',
                                marginBottom: '0.75rem',
                                padding: '0.5rem',
                                background: 'var(--surface-color)',
                                borderRadius: '4px'
                            }}>
                                <span style={{ fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                                    Showing {page * PAGE_SIZE + 1}-{Math.min((page + 1) * PAGE_SIZE, filteredEntries.length)} of {filteredEntries.length}
                                </span>
                                <div style={{ display: 'flex', gap: '0.25rem' }}>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => setPage(0)}
                                        disabled={page === 0}
                                    >
                                        First
                                    </button>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => setPage(p => Math.max(0, p - 1))}
                                        disabled={page === 0}
                                    >
                                        Prev
                                    </button>
                                    <span style={{ padding: '0.25rem 0.5rem', fontSize: '0.85rem' }}>
                                        Page {page + 1} / {totalPages}
                                    </span>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => setPage(p => Math.min(totalPages - 1, p + 1))}
                                        disabled={page >= totalPages - 1}
                                    >
                                        Next
                                    </button>
                                    <button
                                        className="btn btn-secondary"
                                        style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                        onClick={() => setPage(totalPages - 1)}
                                        disabled={page >= totalPages - 1}
                                    >
                                        Last
                                    </button>
                                </div>
                            </div>
                        )}

                    <div style={{
                        display: 'grid',
                        gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))',
                        gap: '1rem'
                    }}>
                        {paginatedEntries.map(entry => {
                            const catStyle = getCategoryStyle(entry.contentCategory);
                            const isClickable = entry.isValidTdb || entry.previewAvailable;
                            return (
                                <div
                                    key={entry.index}
                                    onClick={() => handleSelectEntry(entry)}
                                    style={{
                                        padding: '1rem',
                                        borderRadius: '8px',
                                        border: '1px solid var(--glass-border)',
                                        background: selectedEntry?.index === entry.index
                                            ? 'var(--accent-color-dim)'
                                            : 'var(--surface-color)',
                                        cursor: isClickable ? 'pointer' : 'default',
                                        opacity: isClickable ? 1 : (entry.contentCategory === 'Texture' || entry.entryFormat === 'EA-P8' ? 0.8 : 0.5)
                                    }}
                                >
                                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start' }}>
                                        <div style={{ flex: 1 }}>
                                            <div style={{ fontWeight: '600', marginBottom: '0.25rem' }}>
                                                {entry.teamName || `Entry ${entry.index}`}
                                            </div>
                                            {/* Category badge */}
                                            <span style={{
                                                fontSize: '0.7rem',
                                                padding: '0.125rem 0.5rem',
                                                borderRadius: '4px',
                                                background: catStyle.bg,
                                                color: catStyle.color,
                                                fontWeight: '600'
                                            }}>
                                                {entry.contentCategory || 'Unknown'}
                                            </span>
                                            {entry.playbookType && entry.contentCategory === 'Playbook' && (
                                                <span style={{
                                                    fontSize: '0.7rem',
                                                    padding: '0.125rem 0.5rem',
                                                    borderRadius: '4px',
                                                    marginLeft: '0.25rem',
                                                    background: entry.playbookType === 'Offensive'
                                                        ? 'rgba(0, 150, 0, 0.2)'
                                                        : 'rgba(150, 0, 0, 0.2)',
                                                    color: entry.playbookType === 'Offensive'
                                                        ? '#0f0'
                                                        : '#f66'
                                                }}>
                                                    {entry.playbookType}
                                                    {entry.isGeneric && ' (Generic)'}
                                                </span>
                                            )}
                                        </div>
                                        <span style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                                            #{entry.index}
                                        </span>
                                    </div>

                                    {/* Description */}
                                    {entry.description && (
                                        <div style={{
                                            marginTop: '0.375rem',
                                            fontSize: '0.8rem',
                                            color: 'var(--text-muted)',
                                            fontStyle: 'italic'
                                        }}>
                                            {entry.description}
                                        </div>
                                    )}

                                    <div style={{
                                        marginTop: '0.375rem',
                                        fontSize: '0.8rem',
                                        color: 'var(--text-muted)',
                                        display: 'flex',
                                        gap: '0.75rem',
                                        flexWrap: 'wrap'
                                    }}>
                                        <span>Size: {(entry.size / 1024).toFixed(1)} KB</span>
                                        {entry.tableCount > 0 && <span>{entry.tableCount} tables</span>}
                                        {entry.totalRecords > 0 && <span>{entry.totalRecords} records</span>}
                                        {!entry.isValidTdb && entry.contentCategory !== 'Empty' && entry.contentCategory !== 'Texture' && <span>Not TDB</span>}
                                    </div>

                                    {/* Table names preview */}
                                    {entry.tableNames?.length > 0 && (
                                        <div style={{
                                            marginTop: '0.25rem',
                                            fontSize: '0.7rem',
                                            color: 'var(--text-muted)',
                                            maxHeight: '1.4em',
                                            overflow: 'hidden',
                                            textOverflow: 'ellipsis',
                                            whiteSpace: 'nowrap'
                                        }}>
                                            {entry.tableNames.join(', ')}
                                        </div>
                                    )}

                                    {/* Texture preview */}
                                    {entry.previewAvailable && (
                                        <div style={{ marginTop: '0.5rem' }}>
                                            <TexturePreview
                                                entryIndex={entry.index}
                                                width={entry.width}
                                                height={entry.height}
                                                maxDisplaySize={96}
                                            />
                                        </div>
                                    )}

                                    {/* Entry format badge */}
                                    {entry.entryFormat && entry.entryFormat !== 'Unknown' && (
                                        <div style={{ marginTop: '0.375rem' }}>
                                            <span style={{
                                                fontSize: '0.65rem',
                                                padding: '0.1rem 0.375rem',
                                                borderRadius: '3px',
                                                background: 'rgba(100, 200, 255, 0.15)',
                                                color: '#7dd3fc'
                                            }}>
                                                {entry.entryFormat}
                                                {entry.width && entry.height ? ` ${entry.width}x${entry.height}` : ''}
                                            </span>
                                        </div>
                                    )}

                                    {/* Action buttons */}
                                    {(entry.isValidTdb || entry.contentCategory === 'Texture' || entry.previewAvailable) && (
                                        <div style={{ marginTop: '0.75rem', display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                                            <button
                                                className="btn btn-secondary"
                                                style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                                onClick={(e) => {
                                                    e.stopPropagation();
                                                    handleDownloadEntry(entry);
                                                }}
                                            >
                                                Download .db
                                            </button>
                                            {entry.isValidTdb && onEditEntry && (
                                                <button
                                                    className="btn btn-primary"
                                                    style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                                    disabled={editingIndex === entry.index}
                                                    onClick={(e) => {
                                                        e.stopPropagation();
                                                        handleEditEntry(entry);
                                                    }}
                                                >
                                                    {editingIndex === entry.index ? 'Loading...' : 'Edit Tables'}
                                                </button>
                                            )}
                                            {entry.isPlaybook && entry.contentCategory === 'Playbook' && onSelectPlaybook && (
                                                <button
                                                    className="btn btn-secondary"
                                                    style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                                    onClick={(e) => {
                                                        e.stopPropagation();
                                                        onSelectPlaybook(entry);
                                                    }}
                                                >
                                                    View Playbook
                                                </button>
                                            )}
                                        </div>
                                    )}
                                </div>
                            );
                        })}
                    </div>

                    {/* Pagination controls (bottom) */}
                    {totalPages > 1 && (
                        <div style={{
                            display: 'flex',
                            justifyContent: 'center',
                            gap: '0.25rem',
                            marginTop: '0.75rem'
                        }}>
                            <button
                                className="btn btn-secondary"
                                style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                onClick={() => setPage(p => Math.max(0, p - 1))}
                                disabled={page === 0}
                            >
                                Prev
                            </button>
                            <span style={{ padding: '0.25rem 0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                                {page + 1} / {totalPages}
                            </span>
                            <button
                                className="btn btn-secondary"
                                style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                onClick={() => setPage(p => Math.min(totalPages - 1, p + 1))}
                                disabled={page >= totalPages - 1}
                            >
                                Next
                            </button>
                        </div>
                    )}
                    </div>
                )}
            </div>
        </div>
    );
}

export default TerfExplorer;
