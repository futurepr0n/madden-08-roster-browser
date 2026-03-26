import React, { useState, useEffect, useCallback } from 'react';
import { useNavigate } from 'react-router-dom';
import { analysisApi, filesApi, terfApi, playbookApi, workspaceApi } from '../api';

export function FileAnalysis({ onFileLoaded, onTerfLoaded, onPlaybookFileLoaded, currentWorkspace }) {
    const [files, setFiles] = useState([]);
    const [workspaceFiles, setWorkspaceFiles] = useState([]);
    const [loadingFiles, setLoadingFiles] = useState(true);
    const [analyzing, setAnalyzing] = useState(false);
    const [analysis, setAnalysis] = useState(null);
    const [error, setError] = useState(null);
    const [filter, setFilter] = useState('all');
    const [expandedTables, setExpandedTables] = useState(new Set());
    const [terfFilter, setTerfFilter] = useState('');
    const navigate = useNavigate();

    const fetchFiles = useCallback(async () => {
        try {
            setLoadingFiles(true);
            const [sampleData, wsFiles] = await Promise.all([
                filesApi.getAvailable().catch(() => ({ files: [] })),
                currentWorkspace
                    ? workspaceApi.getFiles().catch(() => [])
                    : Promise.resolve([])
            ]);
            setFiles(sampleData.files || []);
            setWorkspaceFiles(wsFiles || []);
        } catch (err) {
            setError(err.message);
        } finally {
            setLoadingFiles(false);
        }
    }, [currentWorkspace?.id]);

    useEffect(() => {
        fetchFiles();
    }, [fetchFiles]);

    // Clear stale analysis when workspace is closed or deleted
    useEffect(() => {
        if (!currentWorkspace) setAnalysis(null);
    }, [currentWorkspace]);

    const handleAnalyze = async (filePath) => {
        setAnalyzing(true);
        setError(null);
        setAnalysis(null);
        setExpandedTables(new Set());
        setTerfFilter('');

        try {
            const result = await analysisApi.analyze(filePath);
            setAnalysis(result);
        } catch (err) {
            setError(err.response?.data?.error || err.message);
        } finally {
            setAnalyzing(false);
        }
    };

    const handleNavigate = async (link) => {
        if (!analysis) return;

        try {
            setAnalyzing(true);
            setError(null);

            switch (link.loadAction) {
                case 'loadRoster': {
                    const result = await filesApi.load(analysis.originalPath);
                    if (onFileLoaded) {
                        onFileLoaded({ path: result.path, originalName: analysis.fileName });
                    }
                    navigate(link.route);
                    break;
                }
                case 'loadPlaybook': {
                    const result = await filesApi.load(analysis.originalPath);
                    if (onPlaybookFileLoaded) {
                        onPlaybookFileLoaded({ path: result.path, originalName: analysis.fileName });
                    }
                    navigate(link.route);
                    break;
                }
                case 'loadTerf': {
                    const terfResult = await terfApi.loadFromPath(analysis.playgroundPath);
                    if (onTerfLoaded) {
                        onTerfLoaded(terfResult);
                    }
                    navigate(link.route);
                    break;
                }
                case 'loadGameData': {
                    await playbookApi.setGameDataPath(analysis.playgroundPath);
                    navigate(link.route);
                    break;
                }
                case 'loadArt': {
                    navigate(link.route, {
                        state: {
                            artFile: {
                                fileName: analysis.fileName,
                                path: analysis.playgroundPath,
                                isPlayground: true
                            }
                        }
                    });
                    break;
                }
                default:
                    navigate(link.route);
            }
        } catch (err) {
            setError(err.response?.data?.error || err.message);
        } finally {
            setAnalyzing(false);
        }
    };

    const toggleTable = (tableName) => {
        setExpandedTables(prev => {
            const next = new Set(prev);
            if (next.has(tableName)) next.delete(tableName);
            else next.add(tableName);
            return next;
        });
    };

    const expandAllTables = () => {
        if (analysis?.tdb?.tables) {
            setExpandedTables(new Set(analysis.tdb.tables.map(t => t.name)));
        }
    };

    const collapseAllTables = () => setExpandedTables(new Set());

    // Map workspace file types to display categories
    const wsTypeMap = (ft) => {
        switch (ft) {
            case 'roster': case 'roster-archive': return 'roster';
            case 'playbook': case 'playbook-archive': return 'database';
            case 'art': case 'portraits': return 'art';
            case 'data': return 'archive';
            case 'database': return 'database';
            default: return 'unknown';
        }
    };

    // Group workspace files by type
    const wsGrouped = workspaceFiles.reduce((acc, f) => {
        const type = wsTypeMap(f.fileType);
        if (!acc[type]) acc[type] = [];
        acc[type].push({
            path: f.fullPath,
            name: f.fileName,
            description: f.displayLabel !== f.fileName ? f.displayLabel : null,
            fileType: f.fileType,
            sizeFormatted: f.sizeFormatted,
            isWorkspace: true
        });
        return acc;
    }, {});

    // Group sample files by type
    const grouped = files.reduce((acc, f) => {
        const type = f.isArtFile ? 'art' : f.fileType;
        if (!acc[type]) acc[type] = [];
        acc[type].push(f);
        return acc;
    }, {});

    const typeLabels = {
        roster: 'Roster Files',
        franchise: 'Franchise Files',
        database: 'Database / Playbook Files',
        archive: 'TERF Archives (.dat)',
        art: 'Art Archives (.dat)',
        unknown: 'Other Files'
    };

    const typeOrder = ['roster', 'franchise', 'database', 'archive', 'art', 'unknown'];
    const filteredTypes = filter === 'all' ? typeOrder : [filter];
    const hasWorkspaceFiles = workspaceFiles.length > 0;

    // Content type colors for TERF entries
    const contentTypeColor = (type) => {
        switch (type) {
            case 'TDB': return '#4a9eff';
            case 'MMAP': return '#4caf50';
            case 'Empty': return '#666';
            case 'Unknown': return '#ff9800';
            default: return '#999';
        }
    };

    return (
        <div style={{ height: '100%', overflow: 'auto', padding: '0.5rem' }}>
            <h2 style={{ margin: '0 0 1rem 0' }}>File Analysis</h2>

            {!currentWorkspace && (
                <div style={{
                    background: 'rgba(255, 152, 0, 0.1)',
                    border: '1px solid rgba(255, 152, 0, 0.3)',
                    borderRadius: '6px',
                    padding: '0.6rem 1rem',
                    marginBottom: '1rem',
                    fontSize: '0.9rem',
                    color: '#ff9800'
                }}>
                    No active workspace — showing read-only source files
                </div>
            )}

            {/* File Selection */}
            <div style={{
                background: 'var(--surface-color)',
                border: '1px solid var(--glass-border)',
                borderRadius: '8px',
                padding: '1rem',
                marginBottom: '1rem'
            }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.75rem' }}>
                    <h3 style={{ margin: 0 }}>Select a File</h3>
                    <div style={{ display: 'flex', gap: '0.5rem' }}>
                        {['all', 'roster', 'franchise', 'database', 'archive', 'art'].map(f => (
                            <button
                                key={f}
                                className={`btn ${filter === f ? '' : 'btn-secondary'}`}
                                onClick={() => setFilter(f)}
                                style={{ padding: '0.25rem 0.75rem', fontSize: '0.8rem' }}
                            >
                                {f === 'all' ? 'All' : f.charAt(0).toUpperCase() + f.slice(1)}
                            </button>
                        ))}
                    </div>
                </div>

                {loadingFiles ? (
                    <div style={{ padding: '2rem', textAlign: 'center', opacity: 0.6 }}>Loading files...</div>
                ) : (
                    <div style={{ maxHeight: '400px', overflow: 'auto' }}>
                        {/* Workspace files (primary) */}
                        {hasWorkspaceFiles && (
                            <div style={{ marginBottom: '1rem' }}>
                                <div style={{
                                    fontSize: '0.8rem',
                                    fontWeight: 'bold',
                                    color: '#4a9eff',
                                    textTransform: 'uppercase',
                                    marginBottom: '0.5rem',
                                    padding: '0.25rem 0',
                                    borderBottom: '1px solid rgba(74, 158, 255, 0.2)'
                                }}>
                                    Workspace Files
                                </div>
                                {filteredTypes.map(type => {
                                    const typeFiles = wsGrouped[type];
                                    if (!typeFiles?.length) return null;
                                    return (
                                        <div key={`ws-${type}`} style={{ marginBottom: '0.5rem' }}>
                                            <div style={{
                                                fontSize: '0.75rem',
                                                fontWeight: 'bold',
                                                color: 'var(--text-secondary)',
                                                textTransform: 'uppercase',
                                                marginBottom: '0.15rem',
                                                padding: '0.15rem 0'
                                            }}>
                                                {typeLabels[type] || type}
                                            </div>
                                            {typeFiles.map(file => (
                                                <FileRow
                                                    key={file.path}
                                                    file={file}
                                                    isSelected={analysis?.originalPath === file.path}
                                                    onClick={() => handleAnalyze(file.path)}
                                                />
                                            ))}
                                        </div>
                                    );
                                })}
                            </div>
                        )}

                        {/* Sample/server files (secondary when workspace active) */}
                        {files.length > 0 && (
                            <div>
                                {hasWorkspaceFiles && (
                                    <div style={{
                                        fontSize: '0.8rem',
                                        fontWeight: 'bold',
                                        color: 'var(--text-secondary)',
                                        textTransform: 'uppercase',
                                        marginBottom: '0.5rem',
                                        padding: '0.25rem 0',
                                        borderBottom: '1px solid rgba(255,255,255,0.1)'
                                    }}>
                                        Server Files
                                    </div>
                                )}
                                {filteredTypes.map(type => {
                                    const typeFiles = grouped[type];
                                    if (!typeFiles?.length) return null;
                                    return (
                                        <div key={type} style={{ marginBottom: '0.5rem' }}>
                                            <div style={{
                                                fontSize: '0.75rem',
                                                fontWeight: 'bold',
                                                color: 'var(--text-secondary)',
                                                textTransform: 'uppercase',
                                                marginBottom: '0.15rem',
                                                padding: '0.15rem 0'
                                            }}>
                                                {typeLabels[type] || type}
                                            </div>
                                            {typeFiles.map(file => (
                                                <FileRow
                                                    key={file.path}
                                                    file={file}
                                                    isSelected={analysis?.originalPath === file.path}
                                                    onClick={() => handleAnalyze(file.path)}
                                                    readOnly={!currentWorkspace}
                                                />
                                            ))}
                                        </div>
                                    );
                                })}
                            </div>
                        )}
                    </div>
                )}
            </div>

            {/* Error */}
            {error && (
                <div style={{
                    background: 'rgba(255, 0, 0, 0.1)',
                    border: '1px solid rgba(255, 0, 0, 0.3)',
                    borderRadius: '6px',
                    padding: '0.75rem 1rem',
                    marginBottom: '1rem',
                    color: '#ff6b6b'
                }}>
                    {error}
                </div>
            )}

            {/* Loading spinner */}
            {analyzing && (
                <div style={{
                    padding: '3rem',
                    textAlign: 'center',
                    background: 'var(--surface-color)',
                    border: '1px solid var(--glass-border)',
                    borderRadius: '8px',
                    marginBottom: '1rem'
                }}>
                    <div style={{ fontSize: '1.1rem', marginBottom: '0.5rem' }}>Analyzing file...</div>
                    <div style={{ fontSize: '0.85rem', opacity: 0.6 }}>This may take a few seconds for large TERF archives</div>
                </div>
            )}

            {/* Analysis Results */}
            {analysis && !analyzing && (
                <div>
                    {/* File Info Header */}
                    <div style={{
                        background: 'var(--surface-color)',
                        border: '1px solid var(--glass-border)',
                        borderRadius: '8px',
                        padding: '1rem',
                        marginBottom: '1rem'
                    }}>
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start' }}>
                            <div>
                                <h3 style={{ margin: '0 0 0.5rem 0' }}>{analysis.fileName}</h3>
                                <div style={{ display: 'flex', gap: '1.5rem', fontSize: '0.9rem', opacity: 0.8 }}>
                                    <span>Size: {analysis.fileSizeFormatted}</span>
                                    <span>Type: <strong>{analysis.fileType}</strong></span>
                                    <span>Writable: {analysis.isWritable ? 'Yes' : 'Read-only'}</span>
                                </div>
                                {analysis.summary && (
                                    <div style={{ marginTop: '0.5rem', fontSize: '0.9rem' }}>
                                        {analysis.summary}
                                    </div>
                                )}
                            </div>
                            <span style={{
                                background: getTypeBadgeColor(analysis.fileType),
                                color: '#fff',
                                padding: '0.25rem 0.75rem',
                                borderRadius: '12px',
                                fontSize: '0.8rem',
                                fontWeight: 'bold',
                                textTransform: 'uppercase'
                            }}>
                                {analysis.fileType}
                            </span>
                        </div>
                    </div>

                    {/* Navigation Links */}
                    {analysis.navigationLinks?.length > 0 && currentWorkspace && (
                        <div style={{
                            display: 'flex',
                            gap: '0.75rem',
                            marginBottom: '1rem',
                            flexWrap: 'wrap'
                        }}>
                            {analysis.navigationLinks.map((link, i) => (
                                <button
                                    key={i}
                                    className="btn"
                                    onClick={() => handleNavigate(link)}
                                    style={{
                                        padding: '0.75rem 1.25rem',
                                        display: 'flex',
                                        flexDirection: 'column',
                                        alignItems: 'flex-start',
                                        gap: '0.25rem',
                                        minWidth: '200px'
                                    }}
                                >
                                    <span style={{ fontWeight: 'bold' }}>{link.label}</span>
                                    <span style={{ fontSize: '0.8rem', opacity: 0.7 }}>{link.description}</span>
                                </button>
                            ))}
                        </div>
                    )}

                    {/* TDB Content */}
                    {analysis.tdb && (
                        <div style={{
                            background: 'var(--surface-color)',
                            border: '1px solid var(--glass-border)',
                            borderRadius: '8px',
                            padding: '1rem',
                            marginBottom: '1rem'
                        }}>
                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.75rem' }}>
                                <h3 style={{ margin: 0 }}>
                                    Tables ({analysis.tdb.tableCount})
                                    {analysis.tdb.isPlaybook && (
                                        <span style={{
                                            marginLeft: '0.75rem',
                                            fontSize: '0.8rem',
                                            fontWeight: 'normal',
                                            background: analysis.tdb.playbookType === 'Offensive' ? '#2196f3' : '#f44336',
                                            color: '#fff',
                                            padding: '0.15rem 0.5rem',
                                            borderRadius: '8px'
                                        }}>
                                            {analysis.tdb.playbookType}
                                        </span>
                                    )}
                                </h3>
                                <div style={{ display: 'flex', gap: '0.5rem' }}>
                                    <button className="btn btn-secondary" onClick={expandAllTables}
                                        style={{ padding: '0.2rem 0.5rem', fontSize: '0.75rem' }}>
                                        Expand All
                                    </button>
                                    <button className="btn btn-secondary" onClick={collapseAllTables}
                                        style={{ padding: '0.2rem 0.5rem', fontSize: '0.75rem' }}>
                                        Collapse All
                                    </button>
                                </div>
                            </div>

                            {/* Playbook summary */}
                            {analysis.tdb.isPlaybook && analysis.tdb.formationNames?.length > 0 && (
                                <div style={{
                                    marginBottom: '0.75rem',
                                    padding: '0.5rem 0.75rem',
                                    background: 'rgba(255,255,255,0.03)',
                                    borderRadius: '4px',
                                    fontSize: '0.85rem'
                                }}>
                                    <strong>{analysis.tdb.playCount} plays</strong> across <strong>{analysis.tdb.formationCount} formations</strong>:
                                    <span style={{ marginLeft: '0.5rem', opacity: 0.7 }}>
                                        {analysis.tdb.formationNames.join(', ')}
                                    </span>
                                </div>
                            )}

                            {/* Table grid */}
                            <div style={{ maxHeight: '400px', overflow: 'auto' }}>
                                <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
                                    <thead>
                                        <tr style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                            <th style={thStyle}>Table</th>
                                            <th style={{ ...thStyle, textAlign: 'right' }}>Records</th>
                                            <th style={{ ...thStyle, textAlign: 'right' }}>Fields</th>
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {analysis.tdb.tables.map(table => (
                                            <React.Fragment key={table.name}>
                                                <tr
                                                    onClick={() => toggleTable(table.name)}
                                                    style={{
                                                        borderBottom: '1px solid rgba(255,255,255,0.05)',
                                                        cursor: 'pointer'
                                                    }}
                                                    onMouseEnter={e => e.currentTarget.style.background = 'rgba(255,255,255,0.03)'}
                                                    onMouseLeave={e => e.currentTarget.style.background = 'transparent'}
                                                >
                                                    <td style={tdStyle}>
                                                        <span style={{ marginRight: '0.5rem', opacity: 0.4, fontSize: '0.7rem' }}>
                                                            {expandedTables.has(table.name) ? '\u25BC' : '\u25B6'}
                                                        </span>
                                                        <strong>{table.name}</strong>
                                                    </td>
                                                    <td style={{ ...tdStyle, textAlign: 'right' }}>{table.recordCount}</td>
                                                    <td style={{ ...tdStyle, textAlign: 'right' }}>{table.fieldCount}</td>
                                                </tr>
                                                {expandedTables.has(table.name) && table.fields?.length > 0 && (
                                                    <tr>
                                                        <td colSpan={3} style={{ padding: '0 0 0.5rem 2rem' }}>
                                                            <div style={{
                                                                display: 'flex',
                                                                flexWrap: 'wrap',
                                                                gap: '0.35rem',
                                                                padding: '0.5rem 0'
                                                            }}>
                                                                {table.fields.map(field => (
                                                                    <span
                                                                        key={field.name}
                                                                        style={{
                                                                            fontSize: '0.75rem',
                                                                            padding: '0.15rem 0.5rem',
                                                                            background: getFieldTypeBg(field.type),
                                                                            borderRadius: '3px',
                                                                            whiteSpace: 'nowrap'
                                                                        }}
                                                                        title={`${field.type} (${field.bitWidth} bits)`}
                                                                    >
                                                                        {field.name}
                                                                        <span style={{ opacity: 0.5, marginLeft: '0.25rem' }}>
                                                                            {field.bitWidth}b
                                                                        </span>
                                                                    </span>
                                                                ))}
                                                            </div>
                                                        </td>
                                                    </tr>
                                                )}
                                            </React.Fragment>
                                        ))}
                                    </tbody>
                                </table>
                            </div>
                        </div>
                    )}

                    {/* TERF Content */}
                    {analysis.terf && (
                        <div style={{
                            background: 'var(--surface-color)',
                            border: '1px solid var(--glass-border)',
                            borderRadius: '8px',
                            padding: '1rem',
                            marginBottom: '1rem'
                        }}>
                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.75rem' }}>
                                <h3 style={{ margin: 0 }}>
                                    Archive Entries ({analysis.terf.entryCount})
                                </h3>
                                <div style={{ display: 'flex', gap: '1rem', fontSize: '0.85rem', opacity: 0.7 }}>
                                    <span style={{ color: '#4a9eff' }}>TDB: {analysis.terf.tdbCount}</span>
                                    <span style={{ color: '#4caf50' }}>MMAP: {analysis.terf.mmapCount}</span>
                                    <span style={{ color: '#666' }}>Empty: {analysis.terf.emptyCount}</span>
                                    {analysis.terf.unknownCount > 0 && (
                                        <span style={{ color: '#ff9800' }}>Unknown: {analysis.terf.unknownCount}</span>
                                    )}
                                    {analysis.terf.compressedCount > 0 && (
                                        <span>Compressed: {analysis.terf.compressedCount}</span>
                                    )}
                                </div>
                            </div>

                            {/* Search filter */}
                            <input
                                type="text"
                                placeholder="Filter entries by index or type..."
                                value={terfFilter}
                                onChange={e => setTerfFilter(e.target.value)}
                                style={{
                                    width: '100%',
                                    padding: '0.4rem 0.75rem',
                                    marginBottom: '0.5rem',
                                    background: 'rgba(255,255,255,0.05)',
                                    border: '1px solid var(--glass-border)',
                                    borderRadius: '4px',
                                    color: 'inherit',
                                    fontSize: '0.85rem',
                                    boxSizing: 'border-box'
                                }}
                            />

                            <div style={{ maxHeight: '400px', overflow: 'auto' }}>
                                <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
                                    <thead>
                                        <tr style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                            <th style={{ ...thStyle, width: '60px' }}>#</th>
                                            <th style={thStyle}>Type</th>
                                            <th style={{ ...thStyle, textAlign: 'right' }}>Size</th>
                                            <th style={{ ...thStyle, width: '80px' }}>Compressed</th>
                                            <th style={thStyle}>First Bytes</th>
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {analysis.terf.entries
                                            .filter(entry => {
                                                if (!terfFilter) return true;
                                                const q = terfFilter.toLowerCase();
                                                return entry.index.toString().includes(q) ||
                                                    entry.contentType.toLowerCase().includes(q);
                                            })
                                            .map(entry => (
                                                <tr key={entry.index}
                                                    style={{ borderBottom: '1px solid rgba(255,255,255,0.03)' }}>
                                                    <td style={{ ...tdStyle, opacity: 0.5 }}>{entry.index}</td>
                                                    <td style={tdStyle}>
                                                        <span style={{
                                                            color: contentTypeColor(entry.contentType),
                                                            fontWeight: 500
                                                        }}>
                                                            {entry.contentType}
                                                        </span>
                                                    </td>
                                                    <td style={{ ...tdStyle, textAlign: 'right' }}>{entry.sizeFormatted}</td>
                                                    <td style={{ ...tdStyle, textAlign: 'center', opacity: 0.5 }}>
                                                        {entry.isCompressed ? 'Yes' : '-'}
                                                    </td>
                                                    <td style={{ ...tdStyle, fontFamily: 'monospace', fontSize: '0.75rem', opacity: 0.4 }}>
                                                        {entry.firstBytes}
                                                    </td>
                                                </tr>
                                            ))
                                        }
                                    </tbody>
                                </table>
                            </div>
                        </div>
                    )}

                    {/* Limitations */}
                    {analysis.limitations?.length > 0 && (
                        <div style={{
                            background: 'var(--surface-color)',
                            border: '1px solid var(--glass-border)',
                            borderRadius: '8px',
                            padding: '1rem'
                        }}>
                            <h3 style={{ margin: '0 0 0.5rem 0', fontSize: '0.95rem' }}>Known Limitations</h3>
                            <ul style={{ margin: 0, paddingLeft: '1.25rem', fontSize: '0.85rem', opacity: 0.8 }}>
                                {analysis.limitations.map((lim, i) => (
                                    <li key={i} style={{ marginBottom: '0.25rem' }}>{lim}</li>
                                ))}
                            </ul>
                        </div>
                    )}
                </div>
            )}
        </div>
    );
}

function FileRow({ file, isSelected, onClick, readOnly }) {
    return (
        <div
            onClick={onClick}
            style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                padding: '0.5rem 0.75rem',
                borderRadius: '4px',
                cursor: 'pointer',
                background: isSelected ? 'rgba(74, 158, 255, 0.15)' : 'transparent',
                border: isSelected ? '1px solid rgba(74, 158, 255, 0.3)' : '1px solid transparent',
                transition: 'background 0.15s',
            }}
            onMouseEnter={e => {
                if (!isSelected) e.currentTarget.style.background = 'rgba(255,255,255,0.05)';
            }}
            onMouseLeave={e => {
                if (!isSelected) e.currentTarget.style.background = 'transparent';
            }}
        >
            <div>
                <span style={{ fontWeight: 500 }}>{file.name}</span>
                {file.description && (
                    <span style={{ marginLeft: '0.75rem', fontSize: '0.85rem', opacity: 0.6 }}>
                        {file.description}
                    </span>
                )}
                {file.isWorkspace && (
                    <span style={{
                        marginLeft: '0.5rem',
                        fontSize: '0.7rem',
                        padding: '0.1rem 0.35rem',
                        background: 'rgba(74, 158, 255, 0.15)',
                        borderRadius: '3px',
                        color: '#4a9eff'
                    }}>
                        WS
                    </span>
                )}
                {readOnly && (
                    <span style={{
                        marginLeft: '0.5rem',
                        fontSize: '0.7rem',
                        padding: '0.1rem 0.35rem',
                        background: 'rgba(255, 152, 0, 0.15)',
                        borderRadius: '3px',
                        color: '#ff9800'
                    }}>
                        Read-only
                    </span>
                )}
            </div>
            <span style={{ fontSize: '0.8rem', opacity: 0.5, whiteSpace: 'nowrap' }}>
                {file.sizeFormatted}
            </span>
        </div>
    );
}

const thStyle = {
    textAlign: 'left',
    padding: '0.4rem 0.5rem',
    fontWeight: 600,
    fontSize: '0.8rem',
    opacity: 0.6,
    position: 'sticky',
    top: 0,
    background: 'var(--surface-color)',
    zIndex: 1
};

const tdStyle = {
    padding: '0.35rem 0.5rem'
};

function getTypeBadgeColor(type) {
    switch (type) {
        case 'roster': return '#2196f3';
        case 'franchise': return '#9c27b0';
        case 'playbook': return '#4caf50';
        case 'database': return '#607d8b';
        case 'terf': return '#ff9800';
        case 'art-archive': return '#e91e63';
        default: return '#666';
    }
}

function getFieldTypeBg(type) {
    switch (type) {
        case 'tdbString': return 'rgba(76, 175, 80, 0.15)';
        case 'tdbUInt': return 'rgba(33, 150, 243, 0.15)';
        case 'tdbSInt': return 'rgba(255, 152, 0, 0.15)';
        case 'tdbFloat': return 'rgba(156, 39, 176, 0.15)';
        default: return 'rgba(255,255,255,0.05)';
    }
}
