import React, { useEffect, useState } from 'react';
import { modkitApi } from '../api';

// Installs the active workspace into the game folder (Documents\Madden NFL 08), reversibly.
// Roster changes go into the roster file(s) chosen below: the game takes coaches/rosters from the roster it has
// loaded (Rosters\*.ros), not from DB_TEMPLATES (verified in game 2026-12-11).
export function WorkspaceInstallPanel({ currentWorkspace }) {
    const [preview, setPreview] = useState(null);
    const [busy, setBusy] = useState(false);
    const [result, setResult] = useState(null);
    const [error, setError] = useState(null);

    const load = async () => {
        setError(null);
        try { setPreview(await modkitApi.preview()); }
        catch (e) { setError(e.response?.data?.error || e.message); }
    };
    useEffect(() => { if (currentWorkspace) load(); }, [currentWorkspace]);

    const run = async (action, confirmText) => {
        if (confirmText && !window.confirm(confirmText)) return;
        setBusy(true); setResult(null); setError(null);
        try { setResult(await action()); await load(); }
        catch (e) { setError(e.response?.data?.error || e.message); }
        finally { setBusy(false); }
    };

    const toggleRoster = async (name) => {
        const next = preview.rosterTargets.includes(name)
            ? preview.rosterTargets.filter(n => n !== name)
            : [...preview.rosterTargets, name];
        await modkitApi.setRosterTargets(next);
        await load();
    };

    if (!currentWorkspace) return <div className="glass-panel" style={{ padding: '1rem' }}>Open a workspace first.</div>;
    if (!preview) return <div className="glass-panel" style={{ padding: '1rem' }}>{error || 'Checking workspace…'}</div>;

    const box = { padding: '0.75rem 1rem', borderRadius: '6px', border: '1px solid var(--glass-border)', marginBottom: '0.75rem' };
    const nothing = preview.files.length === 0;
    return (
        <div className="glass-panel" style={{ padding: '1rem', maxWidth: 900, overflow: 'auto', height: '100%' }}>
            <h2 style={{ marginTop: 0 }}>Install to Game</h2>
            <div style={box}>
                <div><b>Game folder:</b> {preview.target} {!preview.targetExists && <span style={{ color: '#ef4444' }}>(not found)</span>}</div>
                <div style={{ fontSize: '0.8rem', opacity: 0.8 }}>Close Madden before installing. Existing franchise saves keep their own rosters and coaches.</div>
            </div>

            <div style={box}>
                <b>Changed in this workspace ({preview.files.length})</b>
                {nothing ? <div style={{ opacity: 0.8 }}>Nothing has changed since the workspace was created.</div> : (
                    <ul style={{ margin: '0.25rem 0' }}>
                        {preview.files.map(f => <li key={f}>{f}{preview.notInstalled.includes(f) && <span style={{ color: '#eab308' }}> — not in the game folder, won't be installed</span>}</li>)}
                    </ul>
                )}
            </div>

            <div style={box}>
                <b>Roster files to update</b>
                <div style={{ fontSize: '0.8rem', opacity: 0.8 }}>
                    The game uses the roster loaded in its roster menu. Tick the one(s) you play with.
                    {preview.rosterSource ? ` Roster changes come from ${preview.rosterSource}.` : ' No roster changes in this workspace.'}
                </div>
                {preview.rosterCandidates.map(n => (
                    <label key={n} style={{ display: 'block' }}>
                        <input type="checkbox" checked={preview.rosterTargets.includes(n)} onChange={() => toggleRoster(n)} /> {n}
                    </label>
                ))}
            </div>

            {(preview.warnings.length > 0 || preview.targetMismatch.length > 0) && (
                <div style={{ ...box, borderColor: '#eab308' }}>
                    {preview.warnings.map(w => <div key={w}>⚠ {w}</div>)}
                    {preview.targetMismatch.length > 0 && <div>⚠ These game files differ from what this workspace started from (another mod or earlier install): {preview.targetMismatch.join(', ')}</div>}
                </div>
            )}

            <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                <button className="btn" disabled={busy || nothing || !preview.targetExists}
                    onClick={() => run(() => modkitApi.install(), 'Install this workspace into the game? Replaced files are backed up.')}>
                    Install to Game
                </button>
                <button className="btn btn-secondary" disabled={busy || preview.installCount === 0}
                    onClick={() => run(() => modkitApi.undo(), 'Undo the last install?')}>
                    Undo Last Install ({preview.installCount})
                </button>
                <button className="btn btn-secondary" disabled={busy || !preview.hasOriginals}
                    onClick={() => run(() => modkitApi.restore(), 'Restore every file to how it was before the first install by this tool?')}>
                    Restore Originals
                </button>
            </div>

            {error && <div style={{ color: '#ef4444', marginTop: '0.75rem' }}>{error}</div>}
            {result && (
                <div style={{ marginTop: '0.75rem', color: '#22c55e' }}>
                    Done: {result.installed?.length ?? 0} file(s).{result.notInstalled?.length ? ` Not installed: ${result.notInstalled.join(', ')}.` : ''}
                </div>
            )}
        </div>
    );
}
