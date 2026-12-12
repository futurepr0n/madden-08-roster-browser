import React, { useEffect, useState } from 'react';
import { settingsApi } from '../api';

const gb = (b) => `${(b / 1073741824).toFixed(1)} GB`;

// First step: where the game is. Detected automatically when possible; otherwise the user types the folders.
// Saved only when all three folders check out (the server validates).
export function GameSetup({ onReady, title = 'Set up your game folders' }) {
    const [status, setStatus] = useState(null);
    const [form, setForm] = useState({ installDir: '', dataDir: '', workspacesDir: '' });
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);

    const apply = (st) => {
        setStatus(st);
        setForm({ installDir: st.folders.installDir || '', dataDir: st.folders.dataDir || '', workspacesDir: st.folders.workspacesDir || '' });
    };
    useEffect(() => { settingsApi.get().then(apply).catch(e => setError(e.message)); }, []);

    const save = async () => {
        setBusy(true); setError(null);
        try { const st = await settingsApi.save(form); apply(st); onReady?.(st); }
        catch (e) { if (e.response?.data?.folders) setStatus(e.response.data); else setError(e.response?.data?.error || e.message); }
        finally { setBusy(false); }
    };

    if (!status) return <div style={{ padding: '2rem', opacity: 0.8 }}>{error || 'Looking for your game…'}</div>;
    const row = (label, key, check, help) => (
        <div style={{ marginBottom: '1rem' }}>
            <div style={{ fontWeight: 600 }}>{check.ok ? '✓' : '✗'} {label}</div>
            <input style={{ width: '100%', padding: '0.4rem', marginTop: '0.25rem' }} value={form[key]} disabled={busy}
                onChange={e => setForm({ ...form, [key]: e.target.value })} />
            <div style={{ fontSize: '0.8rem', opacity: 0.8, color: check.ok ? undefined : '#f87171' }}>{check.ok ? help : check.reason}</div>
        </div>
    );
    return (
        <div className="glass-panel" style={{ maxWidth: 760, margin: '2rem auto', padding: '1.5rem' }}>
            <h2 style={{ marginTop: 0 }}>{title}</h2>
            <p style={{ opacity: 0.85 }}>The editor never changes these folders directly. It copies your game into a workspace, and only
                <b> Install to Game</b> writes back (with backups and undo).</p>
            {row('Game data folder (the game loads mods from here)', 'dataDir', status.data, 'Usually Documents\\Madden NFL 08. Workspaces are copies of this folder.')}
            {row('Game install folder', 'installDir', status.install, 'Only read, e.g. if the data folder is missing a core file on first import.')}
            {row('Workspaces folder', 'workspacesDir', status.workspaces, `Each workspace is a full copy of your game data (several GB). Free here: ${gb(status.workspacesFreeBytes)}.`)}
            {error && <div style={{ color: '#f87171', marginBottom: '0.5rem' }}>{error}</div>}
            <button className="btn btn-primary" disabled={busy} onClick={save}>Save and continue</button>
        </div>
    );
}
