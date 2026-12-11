import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { packApi } from '../api';

const box = { border: '1px solid var(--border-color)', borderRadius: 8, padding: '1rem', marginBottom: '1rem' };
const input = { width: '100%', padding: '0.4rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: 6 };
const errOf = async (e) => {
    const d = e.response?.data;
    if (d instanceof Blob) { try { return JSON.parse(await d.text()).error; } catch { return e.message; } }
    return d?.error || e.message;
};
const show = (c) => `${c.table} ${Object.entries(c.key).map(([k, v]) => `${k}=${v}`).join(',')} ${c.field}: ${c.old} → ${c.new}`;

export function PackPanel({ currentWorkspace }) {
    const [meta, setMeta] = useState({ name: '', author: '', version: '1.0', description: '', wholeFiles: false });
    const [file, setFile] = useState(null);
    const [preview, setPreview] = useState(null);
    const [overwrite, setOverwrite] = useState([]);
    const [result, setResult] = useState(null);
    const [franchises, setFranchises] = useState([]);
    const [chosenFra, setChosenFra] = useState([]);
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState(null);

    useEffect(() => { packApi.franchises().then(setFranchises).catch(() => setFranchises([])); }, []);

    const run = async (fn) => { setBusy(true); setError(null); try { await fn(); } catch (e) { setError(await errOf(e)); } finally { setBusy(false); } };

    const doExport = () => run(async () => {
        const r = await packApi.export(meta);
        const a = document.createElement('a'); a.href = URL.createObjectURL(r.blob); a.download = r.name; a.click(); URL.revokeObjectURL(a.href);
        setResult({ kind: 'export', text: `Exported ${r.name}: ${r.summary}.`, warnings: r.warnings });
    });
    const choose = (f) => { setFile(f); setPreview(null); setResult(null); setOverwrite([]); if (f) run(async () => setPreview(await packApi.preview(f))); };
    const doApply = () => run(async () => {
        const r = await packApi.apply(file, overwrite);
        setResult({ kind: 'apply', report: r.report });
        setPreview(await packApi.preview(file));
    });
    const doFranchise = () => {
        if (!window.confirm(`Apply this pack's roster changes to ${chosenFra.length} franchise save(s)? Each is backed up first; changes the save has made to the same fields are kept.`)) return;
        run(async () => setResult({ kind: 'franchise', reports: await packApi.applyFranchises(file, chosenFra, false) }));
    };

    if (!currentWorkspace) return <div style={{ padding: '1rem' }}>Open a workspace first: packs are made from, and installed into, a workspace (your mod project).</div>;
    const rep = preview?.report;

    return (
        <div style={{ padding: '1rem', maxWidth: 900 }}>
            <h2>Packs</h2>
            {error && <div style={{ color: '#ef4444', marginBottom: '0.5rem' }}>{error}</div>}

            <div style={box}>
                <b>Export this workspace as a pack</b>
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 6rem', gap: '0.5rem', margin: '0.5rem 0' }}>
                    <input style={input} placeholder="Pack name" value={meta.name} onChange={e => setMeta({ ...meta, name: e.target.value })} />
                    <input style={input} placeholder="Author" value={meta.author} onChange={e => setMeta({ ...meta, author: e.target.value })} />
                    <input style={input} placeholder="Version" value={meta.version} onChange={e => setMeta({ ...meta, version: e.target.value })} />
                </div>
                <textarea style={{ ...input, minHeight: '3rem' }} placeholder="Description (what the pack changes)" value={meta.description} onChange={e => setMeta({ ...meta, description: e.target.value })} />
                <label style={{ display: 'block', margin: '0.5rem 0', fontSize: '0.85rem' }}>
                    <input type="checkbox" checked={meta.wholeFiles} onChange={e => setMeta({ ...meta, wholeFiles: e.target.checked })} /> Whole files
                    (for players using other tools; replaces their files instead of applying changes on top)
                </label>
                <button className="btn" disabled={busy || !meta.name.trim()} onClick={doExport}>Export pack</button>
            </div>

            <div style={box}>
                <b>Install a pack into this workspace</b>
                <div style={{ margin: '0.5rem 0' }}><input type="file" accept=".m08pack" onChange={e => choose(e.target.files?.[0] || null)} /></div>
                {preview && (
                    <div style={{ fontSize: '0.9rem' }}>
                        <div><b>{preview.pack.meta.name}</b> {preview.pack.meta.version} by {preview.pack.meta.author || 'unknown'} — {preview.pack.meta.description}</div>
                        <ul>
                            <li>Roster changes to apply: {rep.applied} (already in place: {rep.alreadyApplied})</li>
                            <li>Playbook entries replaced: {rep.entriesReplaced.length ? rep.entriesReplaced.join(', ') : 'none'}</li>
                            <li>Files replaced: {rep.filesReplaced.length ? rep.filesReplaced.join(', ') : 'none'}</li>
                            {rep.missing.length > 0 && <li style={{ color: '#eab308' }}>{rep.missing.length} change(s) refer to records this roster doesn't have and will be skipped.</li>}
                        </ul>
                        {rep.conflicts.length > 0 && (
                            <div style={{ marginBottom: '0.5rem' }}>
                                <div style={{ color: '#eab308' }}>Conflicts: you've changed these fields differently. Tick the ones the pack should overwrite (unticked keep yours).</div>
                                {rep.conflicts.map((c, n) => {
                                    const idx = preview.conflictIndexes[n];
                                    return (
                                        <label key={idx} style={{ display: 'block', fontSize: '0.8rem' }}>
                                            <input type="checkbox" checked={overwrite.includes(idx)}
                                                onChange={e => setOverwrite(e.target.checked ? [...overwrite, idx] : overwrite.filter(i => i !== idx))} /> {show(c)}
                                        </label>
                                    );
                                })}
                            </div>
                        )}
                        <button className="btn" disabled={busy} onClick={doApply}>Apply to workspace</button>
                        <span style={{ marginLeft: '0.75rem', fontSize: '0.85rem' }}>Then use <Link to="/install">Install to Game</Link> (runs the check and installs with backups).</span>
                    </div>
                )}
            </div>

            {file && (
                <div style={box}>
                    <b>Update existing franchise saves (optional)</b>
                    <div style={{ fontSize: '0.85rem', margin: '0.25rem 0 0.5rem' }}>
                        A franchise save keeps its own copy of rosters and coaches, so installing a pack doesn't change saves you've already started.
                        Tick saves here only if you want this pack's roster changes in them too.
                    </div>
                    {franchises.length === 0 ? <div style={{ opacity: 0.8 }}>No franchise saves found in Documents\Madden NFL 08\Saved.</div> :
                        franchises.map(f => (
                            <label key={f} style={{ display: 'block' }}>
                                <input type="checkbox" checked={chosenFra.includes(f)} onChange={e => setChosenFra(e.target.checked ? [...chosenFra, f] : chosenFra.filter(x => x !== f))} /> {f}
                            </label>
                        ))}
                    <button className="btn btn-secondary" style={{ marginTop: '0.5rem' }} disabled={busy || chosenFra.length === 0} onClick={doFranchise}>Update selected saves</button>
                </div>
            )}

            {result && (
                <div style={box}>
                    {result.kind === 'export' && <><div>{result.text}</div>{result.warnings.map((w, i) => <div key={i} style={{ color: '#eab308', fontSize: '0.85rem' }}>{w}</div>)}</>}
                    {result.kind === 'apply' && <div>Applied {result.report.applied} roster change(s); {result.report.conflicts.length} kept as yours; {result.report.entriesReplaced.length} playbook entries and {result.report.filesReplaced.length} files replaced.</div>}
                    {result.kind === 'franchise' && Object.entries(result.reports).map(([n, r]) => (
                        <div key={n}>{n}: {r.success ? `${r.applied} applied, ${r.conflicts.length} kept (changed in the save), ${r.missing.length} not found` : r.error}</div>
                    ))}
                </div>
            )}
        </div>
    );
}
