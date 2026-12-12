import React, { useEffect, useState } from 'react';
import { modkitApi, workspaceApi, settingsApi } from '../api';
import { NeedsWorkspace } from './NeedsWorkspace';

const STYLES = [
    { id: 'Numbers', label: 'Numbers (game default)' },
    { id: 'Xbox', label: 'Xbox (A, B, X, Y…)' },
    { id: 'PlayStation', label: 'PlayStation (Cross, Circle…)' },
    { id: 'Custom', label: 'Custom (your PNGs)' },
];
const NAMES = {
    Numbers: ['1', '2', '3', '4', '5', '6', '7', '8', '9', '10', '11', '12'],
    Xbox: ['A', 'B', 'X', 'Y', 'LB', 'RB', 'Back', 'Start', 'LS', 'RS', 'LT', 'RT'],
    PlayStation: ['Cross', 'Circle', 'Square', 'Triangle', 'L1', 'R1', 'Share', 'Options', 'L3', 'R3', 'L2', 'R2'],
    Custom: ['1', '2', '3', '4', '5', '6', '7', '8', '9', '10', '11', '12'],
};

// Gamepad styles: Numbers / Xbox / PlayStation / Custom for every place the game shows buttons
// (text labels, play-call icons, receiver icons, small glyphs, controller pictures), written to the workspace.
export function GamepadPanel({ currentWorkspace }) {
    const [state, setState] = useState(null);   // { style, places, custom } | { error }
    const [choice, setChoice] = useState('Numbers');
    const [busy, setBusy] = useState(false);
    const [report, setReport] = useState(null);
    const [bust, setBust] = useState(0);
    const load = async () => {
        try {
            const s = await modkitApi.gamepad();
            setState(s);
            setChoice(c => (c === 'Numbers' ? s.style : c));
        } catch (e) { setState({ error: e.response?.data?.error || e.message }); }
    };
    useEffect(() => { if (currentWorkspace) load(); }, [currentWorkspace?.id]);
    if (!currentWorkspace) return <NeedsWorkspace what="gamepad styles" />;

    const apply = async () => {
        setBusy(true); setReport(null);
        try { setReport(await modkitApi.applyGamepad(choice)); await load(); }
        catch (e) { setReport({ error: e.response?.data?.error || e.message }); }
        finally { setBusy(false); }
    };
    const upload = async (button, file) => {
        if (!file) return;
        try { await modkitApi.uploadGamepadCustom(button, file); setBust(Date.now()); await load(); }
        catch (e) { setReport({ error: e.response?.data?.error || e.message }); }
    };
    const clear = async (button) => { await modkitApi.deleteGamepadCustom(button); setBust(Date.now()); await load(); };
    const addDbt = async () => {
        const s = await settingsApi.get();
        try { await workspaceApi.replace('DB_TEMPLATES.dat', `${s.folders.dataDir}\\DB_TEMPLATES.dat`); await load(); }
        catch (e) { setReport({ error: e.response?.data?.error || e.message }); }
    };

    const buttons = Array.from({ length: 12 }, (_, i) => i + 1);
    return (
        <div className="glass-panel" style={{ padding: '1rem', maxWidth: 900 }}>
            <h2 style={{ marginTop: 0 }}>Gamepad buttons</h2>
            <p style={{ fontSize: '0.85rem', opacity: 0.85 }}>Madden shows generic gamepads as numbered buttons (1, 2, 3…). Pick the buttons your players know;
                the style is applied everywhere the game shows them. This changes the workspace only; it reaches the game when you use Install to Game.
                Numbers restores the original art and labels.</p>
            {!state ? <div>Loading…</div> : state.error ? <div style={{ color: '#f87171' }}>{state.error}</div> : (<>
                <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
                    <select value={choice} disabled={busy} onChange={e => setChoice(e.target.value)}>
                        {STYLES.map(s => <option key={s.id} value={s.id}>{s.label}</option>)}
                    </select>
                    <button className="btn btn-primary" disabled={busy} onClick={apply}>{busy ? 'Applying…' : `Apply ${choice}`}</button>
                    <span style={{ fontSize: '0.8rem', opacity: 0.7 }}>Current labels: {state.style}</span>
                </div>

                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(6, 1fr)', gap: '0.5rem', marginTop: '0.75rem' }}>
                    {buttons.map(b => (
                        <div key={b} style={{ textAlign: 'center', fontSize: '0.75rem' }}>
                            <div style={{ height: 72, display: 'flex', alignItems: 'center', justifyContent: 'center', background: 'rgba(255,255,255,0.06)', borderRadius: 6 }}>
                                {choice === 'Numbers'
                                    ? <span style={{ fontSize: '1.6rem', opacity: 0.8 }}>{b}</span>
                                    : <img key={`${choice}${bust}`} src={modkitApi.gamepadPreviewUrl(choice, b, bust)} alt={NAMES[choice][b - 1]} style={{ maxHeight: 64, maxWidth: 64 }}
                                        onError={e => { e.currentTarget.style.display = 'none'; }} />}
                            </div>
                            <div>{b}: {NAMES[choice][b - 1]}</div>
                            {choice === 'Custom' && (
                                <div>
                                    <label style={{ cursor: 'pointer', textDecoration: 'underline' }}>
                                        Upload PNG<input type="file" accept="image/png" style={{ display: 'none' }} onChange={e => upload(b, e.target.files[0])} />
                                    </label>
                                    {state.custom?.includes(String(b)) && <> <a href="#" onClick={e => { e.preventDefault(); clear(b); }}>clear</a></>}
                                </div>
                            )}
                        </div>
                    ))}
                </div>
                {choice === 'Custom' && (
                    <div style={{ fontSize: '0.8rem', opacity: 0.85, marginTop: '0.5rem' }}>
                        Buttons without your PNG use the PlayStation icon. The controller picture on Select Sides:{' '}
                        <label style={{ cursor: 'pointer', textDecoration: 'underline' }}>Upload PNG<input type="file" accept="image/png" style={{ display: 'none' }} onChange={e => upload('controller', e.target.files[0])} /></label>
                        {state.custom?.includes('controller') && <> <a href="#" onClick={e => { e.preventDefault(); clear('controller'); }}>clear</a></>}
                    </div>
                )}

                <h3 style={{ marginBottom: '0.25rem' }}>Places that change</h3>
                <ul style={{ fontSize: '0.85rem', margin: 0, paddingLeft: '1.2rem' }}>
                    {state.places.map(p => (
                        <li key={p.name} style={{ opacity: p.available ? 1 : 0.6 }}>
                            {p.name} <span style={{ opacity: 0.6 }}>({p.file}{p.available ? '' : ', not available'})</span>
                            {!p.available && p.file === 'DB_TEMPLATES.dat' && <> <button className="btn btn-secondary" disabled={busy} onClick={addDbt}>Add from game</button></>}
                        </li>
                    ))}
                </ul>

                {report && (report.error ? <div style={{ color: '#f87171', marginTop: '0.5rem' }}>{report.error}</div> : (
                    <div style={{ marginTop: '0.75rem', fontSize: '0.85rem' }}>
                        <strong>Applied {choice}.</strong>
                        <ul style={{ margin: '0.25rem 0', paddingLeft: '1.2rem' }}>{report.changed.map(c => <li key={c}>{c}</li>)}</ul>
                        {report.skipped.length > 0 && (<>
                            <strong style={{ color: '#fbbf24' }}>Skipped</strong>
                            <ul style={{ margin: '0.25rem 0', paddingLeft: '1.2rem' }}>{report.skipped.map(c => <li key={c}>{c}</li>)}</ul>
                        </>)}
                    </div>
                ))}
                <div style={{ fontSize: '0.75rem', opacity: 0.6, marginTop: '0.75rem' }}>
                    PlayStation icons: Kenney Input Prompts (CC0, kenney.nl). PlayStation pads used through DS4Windows or Steam appear as Xbox pads, so choose Xbox for them.
                </div>
            </>)}
        </div>
    );
}
