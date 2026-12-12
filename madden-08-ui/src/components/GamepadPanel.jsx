import React, { useEffect, useState } from 'react';
import { modkitApi, workspaceApi, settingsApi } from '../api';
import { NeedsWorkspace } from './NeedsWorkspace';

// Gamepad button labels: Numbers / Xbox / PlayStation, stored in the workspace's DB_TEMPLATES.dat.
export function GamepadPanel({ currentWorkspace }) {
    const [state, setState] = useState(null);   // { style, generic } | { missing: true } | { error }
    const [busy, setBusy] = useState(false);
    const load = async () => {
        try { setState(await modkitApi.buttonLabels()); }
        catch (e) {
            const msg = e.response?.data?.error || e.message;
            setState(/DB_TEMPLATES/i.test(msg) ? { missing: true, error: msg } : { error: msg });
        }
    };
    useEffect(() => { if (currentWorkspace) load(); }, [currentWorkspace?.id]);
    if (!currentWorkspace) return <NeedsWorkspace what="gamepad labels" />;

    const apply = async (style) => {
        setBusy(true);
        try { setState(await modkitApi.setButtonLabels(style)); } catch (e) { setState({ error: e.response?.data?.error || e.message }); } finally { setBusy(false); }
    };
    const addFrom = async (path) => {
        setBusy(true);
        try { await workspaceApi.replace('DB_TEMPLATES.dat', path); await load(); } catch (e) { setState({ missing: true, error: e.response?.data?.error || e.message }); } finally { setBusy(false); }
    };
    return (
        <div className="glass-panel" style={{ padding: '1rem', maxWidth: 760 }}>
            <h2 style={{ marginTop: 0 }}>Gamepad button labels</h2>
            <p style={{ fontSize: '0.85rem', opacity: 0.85 }}>Madden shows generic gamepads as numbered buttons (1, 2, 3…). Pick the labels your players know.
                This changes the workspace's DB_TEMPLATES.dat; it reaches the game when you use Install to Game.</p>
            {!state ? <div>Loading…</div> : state.missing ? (
                <div>
                    <div style={{ color: '#f87171' }}>This needs DB_TEMPLATES.dat, which this workspace doesn't have.</div>
                    <button className="btn btn-secondary" disabled={busy} onClick={async () => { const s = await settingsApi.get(); addFrom(`${s.folders.dataDir}\\DB_TEMPLATES.dat`); }}>Add from game</button>{' '}
                    <button className="btn btn-secondary" disabled={busy} onClick={() => { const p = window.prompt('Path of a DB_TEMPLATES.dat to use (it is copied):'); if (p) addFrom(p.trim()); }}>Choose file…</button>
                </div>
            ) : state.error ? <div style={{ color: '#f87171' }}>{state.error}</div> : (<>
                <select value={state.style} disabled={busy} onChange={e => apply(e.target.value)}>
                    <option value="Numbers">Numbers (game default)</option>
                    <option value="Xbox">Xbox (A, B, X, Y…)</option>
                    <option value="PlayStation">PlayStation (Square, Cross…)</option>
                </select>
                <div style={{ fontSize: '0.85rem', opacity: 0.85, marginTop: '0.5rem' }}>
                    Game Pad buttons now read: {state.generic.join(', ')}. PlayStation pads used through DS4Windows or Steam appear as Xbox pads, so choose Xbox for them.
                </div>
            </>)}
        </div>
    );
}
