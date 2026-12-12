import React, { useEffect, useRef, useState } from 'react';
import { workspaceApi, settingsApi } from '../api';
import { GameSetup } from './GameSetup';

const size = (b) => b >= 1073741824 ? `${(b / 1073741824).toFixed(1)} GB` : `${(b / 1048576).toFixed(0)} MB`;

const MODES = [
    { mode: 'game', title: 'From my game', text: 'Copies your game data folder as it is.' },
    { mode: 'folder', title: 'From a folder', text: "Someone's mod folder. Anything it doesn't have comes from your game.", ask: 'Folder path' },
    { mode: 'file', title: 'From a file', text: "One file (.ros, .fra, GAMEDATA.dat, DB_TEMPLATES.dat…) replaces your game's copy; everything else comes from your game.", ask: 'File path' },
];

/**
 * Home page. Step 1: game folders (setup). Step 2: start a workspace (always a full copy of the game data folder,
 * so originals are never touched) or open an existing one.
 */
export function WorkspacePicker({ onWorkspaceActivated }) {
    const [settings, setSettings] = useState(null);
    const [workspaces, setWorkspaces] = useState([]);
    const [samples, setSamples] = useState([]);
    const [error, setError] = useState(null);
    const [mode, setMode] = useState(null);
    const [path, setPath] = useState('');
    const [preview, setPreview] = useState(null);
    const [slot, setSlot] = useState('');
    const [creating, setCreating] = useState(null);   // { id, progress }
    const [busy, setBusy] = useState(false);
    const poll = useRef(null);

    const refresh = async () => {
        try {
            const [st, list, src] = await Promise.all([settingsApi.get(), workspaceApi.list(), workspaceApi.getSources().catch(() => [])]);
            setSettings(st); setWorkspaces(list); setSamples(src);
        } catch (e) { setError(e.message); }
    };
    useEffect(() => { refresh(); return () => clearInterval(poll.current); }, []);

    const ready = settings && settings.data.ok && settings.workspaces.ok;
    if (!settings) return <div style={{ padding: '2rem', opacity: 0.8 }}>{error || 'Loading…'}</div>;
    if (!ready) return <GameSetup onReady={refresh} />;

    const errText = (e) => e.response?.data?.error || e.message;
    const choose = (m) => { setMode(m); setPath(''); setPreview(null); setSlot(''); setError(null); if (m === 'game') doPreview('game', ''); };
    const doPreview = async (m, p) => {
        setBusy(true); setError(null); setPreview(null);
        try { const pv = await workspaceApi.preview(m, p); setPreview(pv); setSlot(pv.slot || ''); }
        catch (e) { setError(errText(e)); }
        finally { setBusy(false); }
    };
    const open = async (id) => {
        setBusy(true); setError(null);
        try { onWorkspaceActivated(await workspaceApi.activate(id)); }
        catch (e) { setError(errText(e)); setBusy(false); }
    };
    const create = async () => {
        setError(null);
        try {
            const ws = await workspaceApi.createFrom(mode, path, slot);
            setCreating({ id: ws.id, progress: { copiedFiles: 0, totalFiles: ws.fileCount } });
            poll.current = setInterval(async () => {
                try {
                    const p = await workspaceApi.getCreateProgress(ws.id);
                    setCreating({ id: ws.id, progress: p });
                    if (p.done) {
                        clearInterval(poll.current);
                        if (p.error) { setError(p.cancelled ? 'Cancelled — the partial copy was removed.' : p.error); setCreating(null); }
                        else open(ws.id);
                    }
                } catch (e) { clearInterval(poll.current); setError(errText(e)); setCreating(null); }
            }, 700);
        } catch (e) { setError(errText(e)); }
    };
    const remove = async (w) => {
        if (!window.confirm(`Delete workspace "${w.description || w.id}"? This frees ${w.totalSizeFormatted}. Your game files are not affected.`)) return;
        try { await workspaceApi.delete(w.id); refresh(); } catch (e) { setError(errText(e)); }
    };

    const needSlot = preview && mode === 'file' && !preview.slot;
    const card = { padding: '1rem', cursor: 'pointer', border: '1px solid var(--glass-border)', borderRadius: 8 };
    return (
        <div style={{ maxWidth: 900, margin: '0 auto', padding: '1.5rem 1rem', overflow: 'auto', height: '100%' }}>
            <h1 style={{ fontSize: '1.6rem', margin: '0 0 0.25rem' }}>Madden 08 Editor</h1>
            <p style={{ opacity: 0.8, marginTop: 0 }}>Game data: {settings.folders.dataDir} · <a href="#/" onClick={e => { e.preventDefault(); setSettings({ ...settings, data: { ...settings.data, ok: false } }); }}>change folders</a></p>
            {error && <div style={{ padding: '0.6rem 0.8rem', marginBottom: '1rem', background: 'rgba(239,68,68,0.15)', borderRadius: 8, color: '#f87171' }}>{error}</div>}

            {creating ? (
                <div className="glass-panel" style={{ padding: '1rem' }}>
                    <b>Copying your game data into a new workspace…</b>
                    <div style={{ height: 6, background: 'rgba(255,255,255,0.1)', borderRadius: 3, margin: '0.6rem 0' }}>
                        <div style={{ height: '100%', width: `${100 * (creating.progress.copiedFiles || 0) / Math.max(1, creating.progress.totalFiles)}%`, background: 'var(--accent-color)', borderRadius: 3 }} />
                    </div>
                    <div style={{ fontSize: '0.85rem', opacity: 0.8 }}>{creating.progress.copiedFiles}/{creating.progress.totalFiles} files {creating.progress.currentFile && `· ${creating.progress.currentFile}`}</div>
                    <button className="btn btn-secondary" style={{ marginTop: '0.6rem' }} onClick={() => workspaceApi.cancelCreate(creating.id)}>Cancel</button>
                </div>
            ) : (<>
                <h2 style={{ fontSize: '0.85rem', textTransform: 'uppercase', opacity: 0.7 }}>Start a workspace</h2>
                <p style={{ fontSize: '0.85rem', opacity: 0.8, marginTop: 0 }}>A workspace is a full copy of your game data (several GB). You edit the copy; your game only changes when you use Install to Game.</p>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: '0.75rem' }}>
                    {MODES.map(m => (
                        <div key={m.mode} className="glass-panel" style={{ ...card, borderColor: mode === m.mode ? 'var(--accent-color)' : undefined }} onClick={() => choose(m.mode)}>
                            <h3 style={{ margin: '0 0 0.4rem' }}>{m.title}</h3>
                            <div style={{ fontSize: '0.85rem', opacity: 0.85 }}>{m.text}</div>
                        </div>
                    ))}
                </div>

                {mode && (
                    <div className="glass-panel" style={{ padding: '1rem', marginTop: '0.75rem' }}>
                        {MODES.find(m => m.mode === mode).ask && (
                            <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '0.6rem' }}>
                                <input style={{ flex: 1, padding: '0.4rem' }} placeholder={MODES.find(m => m.mode === mode).ask + ' (e.g. C:\\Users\\you\\Downloads\\MyMod.ros)'}
                                    value={path} onChange={e => { setPath(e.target.value); setPreview(null); }} />
                                <button className="btn btn-secondary" disabled={busy || !path} onClick={() => doPreview(mode, path)}>Check</button>
                            </div>
                        )}
                        {mode === 'folder' && samples.length > 0 && (
                            <div style={{ fontSize: '0.8rem', marginBottom: '0.5rem' }}>Bundled sample folders: {samples.map(s => (
                                <a key={s.name} href="#/" style={{ marginRight: '0.6rem' }} onClick={e => { e.preventDefault(); setPath(s.path); doPreview('folder', s.path); }}>{s.name}</a>))}
                            </div>
                        )}
                        {busy && !preview && <div style={{ opacity: 0.8 }}>Checking…</div>}
                        {preview && (<>
                            <div>{preview.fileCount} files · {size(preview.totalBytes)} · free space {size(preview.freeBytes)}</div>
                            {!preview.enough && <div style={{ color: '#f87171' }}>Not enough free space (needs the copy plus 1 GB spare). Free some space or change the workspaces folder.</div>}
                            {preview.fallbacks.length > 0 && <div style={{ fontSize: '0.85rem' }}>Not in your game data folder, so copied from the install folder: {preview.fallbacks.join(', ')}</div>}
                            {preview.skipped.length > 0 && <details style={{ fontSize: '0.8rem', opacity: 0.85 }}><summary>{preview.skipped.length} files not copied (backups made by tools)</summary>{preview.skipped.map(s => <div key={s}>{s}</div>)}</details>}
                            {needSlot && (
                                <div style={{ marginTop: '0.5rem' }}>
                                    <b>Which file does it replace?</b>{' '}
                                    <select value={slot} onChange={e => setSlot(e.target.value)}>
                                        <option value="">Choose…</option>
                                        {preview.slotChoices.map(c => <option key={c} value={c}>{c === 'new' ? 'Add as a new file' : c}</option>)}
                                    </select>
                                </div>
                            )}
                            {preview.slot && mode === 'file' && <div style={{ fontSize: '0.85rem' }}>Replaces: {preview.slot}</div>}
                            <button className="btn btn-primary" style={{ marginTop: '0.6rem' }} disabled={!preview.enough || (needSlot && !slot)} onClick={create}>Create workspace</button>
                        </>)}
                    </div>
                )}

                <h2 style={{ fontSize: '0.85rem', textTransform: 'uppercase', opacity: 0.7, marginTop: '1.5rem' }}>Your workspaces</h2>
                {workspaces.length === 0 ? <div style={{ opacity: 0.7 }}>None yet.</div> : workspaces.map(w => (
                    <div key={w.id} className="glass-panel" style={{ padding: '0.7rem 1rem', marginBottom: '0.5rem', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                        <div>
                            <div style={{ fontWeight: 600 }}>{w.description || w.id} {w.legacy && <span style={{ fontSize: '0.7rem', opacity: 0.8 }}>(older workspace)</span>}</div>
                            <div style={{ fontSize: '0.8rem', opacity: 0.75 }}>{new Date(w.created).toLocaleString()} · {w.fileCount} files · {w.totalSizeFormatted}</div>
                        </div>
                        <div style={{ display: 'flex', gap: '0.4rem' }}>
                            <button className="btn btn-primary" disabled={busy} onClick={() => open(w.id)}>Open</button>
                            {w.legacy && <button className="btn btn-secondary" disabled={busy} title="Moves it to the workspaces folder and copies in whatever it lacks from your game (keeps its own files)"
                                onClick={async () => { setBusy(true); setError(null); try { await workspaceApi.upgrade(w.id); await refresh(); } catch (e) { setError(errText(e)); } finally { setBusy(false); } }}>Upgrade to full</button>}
                            <button className="btn btn-secondary" disabled={busy} onClick={() => remove(w)}>Delete</button>
                        </div>
                    </div>
                ))}
            </>)}
        </div>
    );
}
