import React, { useState, useEffect, useRef } from 'react';
import { workspaceApi } from '../api';

/**
 * WorkspacePicker - Landing page for selecting or creating a workspace session.
 *
 * Two sections:
 * 1. Start New Session - pick modded or original (copies ALL files with progress)
 * 2. Resume Session - list existing workspace playgrounds
 */
export function WorkspacePicker({ onWorkspaceActivated, onManualLoad }) {
    const [sources, setSources] = useState([]);
    const [workspaces, setWorkspaces] = useState([]);
    const [loading, setLoading] = useState(true);
    const [activatingWorkspace, setActivatingWorkspace] = useState(null);
    const [error, setError] = useState(null);

    // Copy progress state
    const [copyingSource, setCopyingSource] = useState(null); // source name being copied
    const [copyProgress, setCopyProgress] = useState(null); // { totalFiles, copiedFiles, currentFile, done }
    const [createdWorkspaceId, setCreatedWorkspaceId] = useState(null);
    const pollRef = useRef(null);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [sourcesData, workspacesData] = await Promise.all([
                    workspaceApi.getSources(),
                    workspaceApi.list()
                ]);
                setSources(sourcesData);
                setWorkspaces(workspacesData);
            } catch (err) {
                setError(err.message);
            } finally {
                setLoading(false);
            }
        };
        fetchData();

        return () => {
            if (pollRef.current) clearInterval(pollRef.current);
        };
    }, []);

    const handleCreate = async (sourceName) => {
        setCopyingSource(sourceName);
        setCopyProgress(null);
        setError(null);

        try {
            const workspace = await workspaceApi.create(sourceName);
            setCreatedWorkspaceId(workspace.id);

            // Start polling for progress
            pollRef.current = setInterval(async () => {
                try {
                    const progress = await workspaceApi.getCreateProgress(workspace.id);
                    setCopyProgress(progress);

                    if (progress.done) {
                        clearInterval(pollRef.current);
                        pollRef.current = null;

                        // Auto-activate the workspace
                        const activated = await workspaceApi.activate(workspace.id);
                        setCopyingSource(null);
                        setCopyProgress(null);
                        setCreatedWorkspaceId(null);
                        onWorkspaceActivated(activated);
                    }
                } catch (err) {
                    console.error('Progress poll error:', err);
                }
            }, 500);
        } catch (err) {
            setError(err.message);
            setCopyingSource(null);
        }
    };

    const handleActivate = async (workspaceId) => {
        setActivatingWorkspace(workspaceId);
        setError(null);
        try {
            const workspace = await workspaceApi.activate(workspaceId);
            onWorkspaceActivated(workspace);
        } catch (err) {
            setError(err.message);
        } finally {
            setActivatingWorkspace(null);
        }
    };

    const handleDelete = async (workspaceId) => {
        if (!window.confirm('Delete this workspace? This cannot be undone.')) return;
        try {
            await workspaceApi.delete(workspaceId);
            setWorkspaces(prev => prev.filter(w => w.id !== workspaceId));
        } catch (err) {
            setError(err.message);
        }
    };

    const formatDate = (dateStr) => {
        const date = new Date(dateStr);
        return date.toLocaleDateString('en-US', {
            month: 'short', day: 'numeric', year: 'numeric',
            hour: 'numeric', minute: '2-digit'
        });
    };

    const formatSize = (bytes) => {
        if (!bytes) return '';
        if (bytes < 1024) return `${bytes} B`;
        if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
        if (bytes < 1024 * 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
        return `${(bytes / (1024 * 1024 * 1024)).toFixed(2)} GB`;
    };

    if (loading) {
        return (
            <div style={{ display: 'flex', justifyContent: 'center', alignItems: 'center', height: '100%' }}>
                <p style={{ color: 'var(--text-muted)', fontSize: '1.1rem' }}>Loading workspace data...</p>
            </div>
        );
    }

    return (
        <div style={{ maxWidth: '900px', margin: '0 auto', padding: '2rem 1rem' }}>
            <div style={{ textAlign: 'center', marginBottom: '2rem' }}>
                <h1 style={{ fontSize: '1.75rem', margin: '0 0 0.5rem 0' }}>Madden 08 Editor</h1>
                <p style={{ color: 'var(--text-muted)', margin: 0 }}>
                    Create a workspace session to start editing game data files.
                </p>
            </div>

            {error && (
                <div style={{
                    padding: '0.75rem 1rem',
                    marginBottom: '1.5rem',
                    background: 'rgba(239, 68, 68, 0.15)',
                    border: '1px solid rgba(239, 68, 68, 0.3)',
                    borderRadius: '8px',
                    color: '#f87171'
                }}>
                    {error}
                </div>
            )}

            {/* Start New Session */}
            <section style={{ marginBottom: '2rem' }}>
                <h2 style={{ margin: '0 0 1rem 0', color: 'var(--text-muted)', textTransform: 'uppercase', letterSpacing: '0.05em', fontSize: '0.85rem' }}>
                    Start New Session
                </h2>
                <div style={{
                    display: 'grid',
                    gridTemplateColumns: sources.length > 1 ? 'repeat(auto-fit, minmax(350px, 1fr))' : '1fr',
                    gap: '1rem'
                }}>
                    {sources.map(source => (
                        <div
                            key={source.name}
                            className="glass-panel"
                            style={{
                                padding: '1.5rem',
                                cursor: copyingSource ? 'default' : 'pointer',
                                transition: 'all 0.15s ease',
                                opacity: copyingSource && copyingSource !== source.name ? 0.5 : 1
                            }}
                            onClick={() => !copyingSource && handleCreate(source.name)}
                            onMouseEnter={e => { if (!copyingSource) e.currentTarget.style.borderColor = 'var(--accent-color)'; }}
                            onMouseLeave={e => e.currentTarget.style.borderColor = ''}
                        >
                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start' }}>
                                <div>
                                    <h3 style={{ margin: '0 0 0.5rem 0', fontSize: '1.2rem' }}>
                                        {source.name === 'modded' ? 'Modded (JINX 2025)' : 'Original (2007)'}
                                    </h3>
                                    <p style={{ color: 'var(--text-muted)', margin: '0 0 0.75rem 0', fontSize: '0.9rem' }}>
                                        {source.name === 'modded'
                                            ? 'Community-modded data with updated rosters, portraits, and playbooks.'
                                            : 'Factory original game data as shipped in 2007.'}
                                    </p>
                                </div>
                                <span style={{
                                    padding: '0.25rem 0.5rem',
                                    borderRadius: '4px',
                                    fontSize: '0.75rem',
                                    fontWeight: '600',
                                    background: source.name === 'modded'
                                        ? 'rgba(168, 85, 247, 0.2)' : 'rgba(59, 130, 246, 0.2)',
                                    color: source.name === 'modded' ? '#c084fc' : '#60a5fa'
                                }}>
                                    {source.name}
                                </span>
                            </div>

                            <div style={{
                                display: 'flex',
                                gap: '1rem',
                                fontSize: '0.8rem',
                                color: 'var(--text-muted)',
                                marginBottom: '0.75rem'
                            }}>
                                <span>{source.fileCount} files</span>
                                <span>{source.totalSizeFormatted}</span>
                            </div>

                            <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                                {source.hasDbTemplates && (
                                    <span style={featureBadgeStyle('#4ade80')}>Roster</span>
                                )}
                                {source.hasGameData && (
                                    <span style={featureBadgeStyle('#60a5fa')}>Playbooks</span>
                                )}
                                {source.hasPortraits && (
                                    <span style={featureBadgeStyle('#facc15')}>Portraits</span>
                                )}
                            </div>

                            {/* Copy Progress Bar */}
                            {copyingSource === source.name && (
                                <div style={{ marginTop: '1rem' }}>
                                    <div style={{
                                        height: '6px',
                                        background: 'rgba(255,255,255,0.1)',
                                        borderRadius: '3px',
                                        overflow: 'hidden',
                                        marginBottom: '0.5rem'
                                    }}>
                                        <div style={{
                                            height: '100%',
                                            width: copyProgress
                                                ? `${(copyProgress.copiedFiles / copyProgress.totalFiles) * 100}%`
                                                : '0%',
                                            background: 'var(--accent-color)',
                                            borderRadius: '3px',
                                            transition: 'width 0.3s ease'
                                        }} />
                                    </div>
                                    <div style={{
                                        fontSize: '0.8rem',
                                        color: 'var(--accent-color)',
                                        display: 'flex',
                                        justifyContent: 'space-between'
                                    }}>
                                        <span>
                                            Copying files... {copyProgress ? `${copyProgress.copiedFiles}/${copyProgress.totalFiles}` : '0/?'}
                                        </span>
                                        {copyProgress?.currentFile && (
                                            <span style={{ color: 'var(--text-muted)', maxWidth: '200px', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                                                {copyProgress.currentFile}
                                                {copyProgress.currentFileSize > 0 && ` (${formatSize(copyProgress.currentFileSize)})`}
                                            </span>
                                        )}
                                    </div>
                                </div>
                            )}
                        </div>
                    ))}
                </div>
            </section>

            {/* Resume Session */}
            {workspaces.length > 0 && (
                <section style={{ marginBottom: '2rem' }}>
                    <h2 style={{ margin: '0 0 1rem 0', color: 'var(--text-muted)', textTransform: 'uppercase', letterSpacing: '0.05em', fontSize: '0.85rem' }}>
                        Resume Session ({workspaces.length})
                    </h2>
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
                        {workspaces.map(ws => (
                            <div
                                key={ws.id}
                                className="glass-panel"
                                style={{
                                    padding: '1rem 1.25rem',
                                    display: 'flex',
                                    justifyContent: 'space-between',
                                    alignItems: 'center',
                                    cursor: activatingWorkspace ? 'default' : 'pointer',
                                    opacity: activatingWorkspace && activatingWorkspace !== ws.id ? 0.5 : 1
                                }}
                                onClick={() => !activatingWorkspace && handleActivate(ws.id)}
                                onMouseEnter={e => { if (!activatingWorkspace) e.currentTarget.style.borderColor = 'var(--accent-color)'; }}
                                onMouseLeave={e => e.currentTarget.style.borderColor = ''}
                            >
                                <div>
                                    <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', marginBottom: '0.25rem' }}>
                                        <span style={{ fontWeight: '600' }}>
                                            {ws.source === 'modded' ? 'Modded' : 'Original'} Session
                                        </span>
                                        <span style={{
                                            padding: '0.125rem 0.375rem',
                                            borderRadius: '3px',
                                            fontSize: '0.7rem',
                                            fontWeight: '600',
                                            background: ws.source === 'modded'
                                                ? 'rgba(168, 85, 247, 0.2)' : 'rgba(59, 130, 246, 0.2)',
                                            color: ws.source === 'modded' ? '#c084fc' : '#60a5fa'
                                        }}>
                                            {ws.source}
                                        </span>
                                        <span style={{
                                            fontSize: '0.75rem',
                                            color: 'var(--text-muted)'
                                        }}>
                                            {ws.fileCount} files | {ws.totalSizeFormatted}
                                        </span>
                                    </div>
                                    <span style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                                        {formatDate(ws.created)}
                                    </span>
                                </div>

                                <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                                    {activatingWorkspace === ws.id ? (
                                        <span style={{ color: 'var(--accent-color)', fontSize: '0.85rem' }}>Activating...</span>
                                    ) : (
                                        <>
                                            <button
                                                className="btn btn-primary"
                                                style={{ fontSize: '0.8rem', padding: '0.375rem 0.75rem' }}
                                                onClick={(e) => { e.stopPropagation(); handleActivate(ws.id); }}
                                            >
                                                Resume
                                            </button>
                                            <button
                                                className="btn btn-secondary"
                                                style={{ fontSize: '0.8rem', padding: '0.375rem 0.75rem', color: '#f87171' }}
                                                onClick={(e) => { e.stopPropagation(); handleDelete(ws.id); }}
                                            >
                                                Delete
                                            </button>
                                        </>
                                    )}
                                </div>
                            </div>
                        ))}
                    </div>
                </section>
            )}

            {/* Manual Load */}
            <section>
                <div style={{
                    padding: '1rem 1.25rem',
                    border: '1px dashed var(--glass-border)',
                    borderRadius: '8px',
                    textAlign: 'center',
                    cursor: 'pointer'
                }}
                    onClick={onManualLoad}
                    onMouseEnter={e => e.currentTarget.style.borderColor = 'var(--accent-color)'}
                    onMouseLeave={e => e.currentTarget.style.borderColor = 'var(--glass-border)'}
                >
                    <p style={{ margin: '0 0 0.25rem 0', fontWeight: '500' }}>Manual File Load</p>
                    <p style={{ margin: 0, color: 'var(--text-muted)', fontSize: '0.85rem' }}>
                        Load individual .ros, .fra, .db, or .dat files without a workspace session.
                    </p>
                </div>
            </section>
        </div>
    );
}

const featureBadgeStyle = (color) => ({
    padding: '0.125rem 0.5rem',
    borderRadius: '4px',
    fontSize: '0.75rem',
    fontWeight: '500',
    background: `${color}22`,
    color: color,
    border: `1px solid ${color}44`
});

export default WorkspacePicker;
