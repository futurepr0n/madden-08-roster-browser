import React, { useEffect, useState } from 'react';
import { workspaceApi } from '../api';
import { NeedsWorkspace } from './NeedsWorkspace';

const size = (b) => b >= 1048576 ? `${(b / 1048576).toFixed(1)} MB` : `${Math.ceil(b / 1024)} KB`;
const originText = (o) => o === 'game' ? 'your game' : o === 'install' ? 'game install folder'
    : o === 'unknown' ? 'unknown (older workspace)' : o.replace(/^(folder|file|swapped):/, (m, k) => ({ folder: 'mod folder ', file: 'file ', swapped: 'swapped in from ' })[k]);

// Every file in the workspace, where it came from, and whether it was edited. Swap in another file (undoable) or reset one.
export function WorkspaceFiles({ currentWorkspace }) {
    const [rows, setRows] = useState(null);
    const [filter, setFilter] = useState('');
    const [error, setError] = useState(null);
    const [busy, setBusy] = useState(false);
    const load = async () => { try { setRows(await workspaceApi.files2()); } catch (e) { setError(e.response?.data?.error || e.message); } };
    useEffect(() => { if (currentWorkspace) load(); }, [currentWorkspace?.id]);
    if (!currentWorkspace) return <NeedsWorkspace what="the workspace files" />;

    const run = async (fn) => {
        setBusy(true); setError(null);
        try { await fn(); await load(); } catch (e) { setError(e.response?.data?.error || e.message); } finally { setBusy(false); }
    };
    const replace = (r) => {
        const p = window.prompt(`Path of the file to use instead of ${r.relPath} (it is copied; the original stays untouched):`);
        if (p) run(() => workspaceApi.replace(r.relPath, p.trim().replace(/^"|"$/g, '')));
    };
    const reset = (r) => run(async () => {
        const res = await workspaceApi.reset(r.relPath, false);
        if (!res.done && res.sourceChanged &&
            window.confirm(`Where ${r.relPath} came from has changed since this workspace was made (for example after an install). Use its current version?`))
            await workspaceApi.reset(r.relPath, true);
    });

    const shown = (rows || []).filter(r => r.relPath.toLowerCase().includes(filter.toLowerCase()));
    return (
        <div className="glass-panel" style={{ padding: '1rem', height: '100%', overflow: 'auto' }}>
            <h2 style={{ marginTop: 0 }}>Workspace files</h2>
            <p style={{ fontSize: '0.85rem', opacity: 0.8 }}>{currentWorkspace.description || currentWorkspace.id}. Changes here stay in the workspace until Install to Game.</p>
            {error && <div style={{ color: '#f87171', marginBottom: '0.5rem' }}>{error}</div>}
            <input placeholder="Filter…" value={filter} onChange={e => setFilter(e.target.value)} style={{ padding: '0.3rem', marginBottom: '0.5rem' }} />
            {!rows ? <div>Loading…</div> : (
                <table style={{ width: '100%', fontSize: '0.85rem', borderCollapse: 'collapse' }}>
                    <thead><tr style={{ textAlign: 'left' }}><th>File</th><th>Size</th><th>From</th><th>Edited</th><th /></tr></thead>
                    <tbody>{shown.map(r => (
                        <tr key={r.relPath} style={{ borderTop: '1px solid var(--glass-border)' }}>
                            <td>{r.relPath}</td><td>{size(r.size)}</td><td>{originText(r.origin)}</td><td>{r.edited ? 'yes' : ''}</td>
                            <td style={{ whiteSpace: 'nowrap' }}>
                                <button className="btn btn-secondary" style={{ padding: '0.1rem 0.4rem', fontSize: '0.75rem' }} disabled={busy} onClick={() => replace(r)}>Replace with…</button>{' '}
                                {r.canUndoSwap && <button className="btn btn-secondary" style={{ padding: '0.1rem 0.4rem', fontSize: '0.75rem' }} disabled={busy} onClick={() => run(() => workspaceApi.undoSwap(r.relPath))}>Undo swap</button>}{' '}
                                {r.edited && <button className="btn btn-secondary" style={{ padding: '0.1rem 0.4rem', fontSize: '0.75rem' }} disabled={busy} onClick={() => reset(r)}>Reset</button>}
                            </td>
                        </tr>))}
                    </tbody>
                </table>
            )}
        </div>
    );
}
