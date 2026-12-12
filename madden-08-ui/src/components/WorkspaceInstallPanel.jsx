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
    const [check, setCheck] = useState(null);       // { issues, errors, warnings } or { unavailable: message }
    const [buttons, setButtons] = useState(null);   // { style, generic } or { unavailable: message }

    const runCheck = async () => {
        try { setCheck(await modkitApi.check()); }
        catch (e) { setCheck({ unavailable: e.response?.data?.error || e.message }); }
    };
    const load = async () => {
        setError(null);
        try { setPreview(await modkitApi.preview()); }
        catch (e) { setError(e.response?.data?.error || e.message); }
        await runCheck();
        try { setButtons(await modkitApi.buttonLabels()); }
        catch (e) { setButtons({ unavailable: e.response?.data?.error || e.message }); }
    };
    const applyButtons = async (style) => {
        setBusy(true); setError(null);
        try { setButtons(await modkitApi.setButtonLabels(style)); setPreview(await modkitApi.preview()); }
        catch (e) { setError(e.response?.data?.error || e.message); }
        finally { setBusy(false); }
    };
    const applyFix = async (ids) => {
        setBusy(true); setError(null);
        try { setCheck(await modkitApi.fix(ids)); setPreview(await modkitApi.preview()); }
        catch (e) { setError(e.response?.data?.error || e.message); }
        finally { setBusy(false); }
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
    const nothing = preview.files.length === 0 && !preview.rosterUnsaved;   // unsaved roster edits are saved on install
    return (
        <div className="glass-panel" style={{ padding: '1rem', maxWidth: 900, overflow: 'auto', height: '100%' }}>
            <h2 style={{ marginTop: 0 }}>Install to Game</h2>
            <div style={box}>
                <div><b>Game folder:</b> {preview.target} {!preview.targetExists && <span style={{ color: '#ef4444' }}>(not found)</span>}</div>
                <div style={{ fontSize: '0.8rem', opacity: 0.8 }}>Close Madden before installing. Existing franchise saves keep their own rosters and coaches.</div>
            </div>

            <div style={box}>
                <b>Gamepad button labels</b>
                {buttons?.unavailable ? <div style={{ fontSize: '0.8rem', opacity: 0.8 }}>{buttons.unavailable}</div> : buttons && (<>
                    <div style={{ margin: '0.3rem 0' }}>
                        <select value={buttons.style} disabled={busy} onChange={e => applyButtons(e.target.value)}>
                            <option value="Numbers">Numbers (game default)</option>
                            <option value="Xbox">Xbox (A, B, X, Y…)</option>
                            <option value="PlayStation">PlayStation (Square, Cross…)</option>
                        </select>
                    </div>
                    <div style={{ fontSize: '0.8rem', opacity: 0.8 }}>
                        Game Pad buttons now read: {buttons.generic.join(', ')}. Applies to pads the game shows as numbered buttons.
                        PlayStation pads used through DS4Windows or Steam appear as Xbox pads, so choose Xbox for them. Takes effect after Install to Game.
                    </div>
                </>)}
            </div>

            <div style={box}>
                <b>Check</b> <button className="btn btn-secondary" style={{ padding: '0.1rem 0.5rem', fontSize: '0.75rem' }} disabled={busy} onClick={runCheck}>Re-run</button>
                {!check ? <div style={{ opacity: 0.8 }}>Checking…</div>
                    : check.unavailable ? <div style={{ opacity: 0.8 }}>{check.unavailable}</div>
                    : check.issues.length === 0 ? <div style={{ color: '#22c55e' }}>Teams, head coaches and playbooks are consistent.</div>
                    : Object.entries(check.issues.reduce((g, i) => ((g[i.kind] = g[i.kind] || []).push(i), g), {})).map(([kind, items]) => {
                        const fixable = items.filter(i => i.fix).map(i => i.id);
                        return (
                            <div key={kind} style={{ marginTop: '0.5rem' }}>
                                <div style={{ fontWeight: 600, color: { error: '#ef4444', warning: '#eab308', info: '#60a5fa' }[items[0].severity] }}>
                                    {{ error: 'Error', warning: 'Warning', info: 'Info' }[items[0].severity]}: {kind} ({items.length})
                                    {fixable.length > 1 && items[0].severity !== 'info' && <button className="btn btn-secondary" style={{ marginLeft: '0.5rem', padding: '0.1rem 0.5rem', fontSize: '0.75rem' }} disabled={busy}
                                        onClick={() => window.confirm(`Apply ${fixable.length} fixes of this kind to the open roster?`) && applyFix(fixable)}>Fix all</button>}
                                </div>
                                <ul style={{ margin: '0.25rem 0', fontSize: '0.85rem' }}>
                                    {items.map(i => (
                                        <li key={i.id}>{i.message}{' '}
                                            {i.fix && <button className="btn btn-secondary" style={{ padding: '0 0.4rem', fontSize: '0.7rem' }} disabled={busy} onClick={() => applyFix([i.id])}>Fix</button>}
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        );
                    })}
                {check?.issues?.length > 0 && <div style={{ fontSize: '0.8rem', opacity: 0.8, marginTop: '0.25rem' }}>Fixes change the open roster (they're installed with it). Warnings can be left as they are if your mod intends them.</div>}
            </div>

            <div style={box}>
                <b>Changed in this workspace ({preview.files.length})</b>
                {preview.rosterUnsaved && <div style={{ color: '#eab308' }}>The open roster has unsaved edits (e.g. fixes from Check); Install saves them first.</div>}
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
                    {preview.rosterSource
                        ? <> <b>Each ticked roster file will be replaced entirely</b> by this workspace's roster ({preview.rosterSource}); the current file is backed up and can be undone. Only tick rosters this workspace is based on, or edits made in them since will be lost.</>
                        : ' No roster changes in this workspace.'}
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
                <button className="btn" disabled={busy || nothing || !preview.targetExists || (check?.errors > 0)}
                    title={check?.errors > 0 ? 'Fix the errors in Check first' : ''}
                    onClick={() => run(() => modkitApi.install(),
                        (check?.warnings > 0 ? `The check reports ${check.warnings} warning(s). ` : '') + 'Install this workspace into the game? Replaced files are backed up.')}>
                    Install to Game
                </button>
                <button className="btn btn-secondary" disabled={busy || preview.installCount === 0}
                    onClick={async () => {
                        if (!window.confirm('Undo the last install?')) return;
                        setBusy(true); setResult(null); setError(null);
                        try { setResult(await modkitApi.undo()); }
                        catch (e) {
                            const msg = e.response?.data?.error || e.message;
                            if (msg.includes('changed after the install') &&
                                window.confirm(msg + '\n\nForce the undo? The changed files are backed up first.')) {
                                try { setResult(await modkitApi.undo(undefined, true)); } catch (e2) { setError(e2.response?.data?.error || e2.message); }
                            } else setError(msg);
                        }
                        finally { setBusy(false); await load(); }
                    }}>
                    Undo Last Install ({preview.installCount})
                </button>
                <button className="btn btn-secondary" disabled={busy || !preview.hasOriginals}
                    onClick={() => run(() => modkitApi.restore(), 'Restore every file to how it was before the first install by this tool?\n\nThis also clears the undo history. The current files are backed up to _modkit_restore_backups first.')}>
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
