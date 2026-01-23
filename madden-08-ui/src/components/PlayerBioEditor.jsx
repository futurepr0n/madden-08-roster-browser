import React, { useEffect, useState } from 'react';
import { useFormContext } from 'react-hook-form';
import { teamsApi } from '../api';

const POSITIONS = ['QB', 'HB', 'FB', 'WR', 'TE', 'LT', 'LG', 'C', 'RG', 'RT', 'LE', 'RE', 'DT', 'LOLB', 'MLB', 'ROLB', 'CB', 'FS', 'SS', 'K', 'P'];

export function PlayerBioEditor() {
    const { register } = useFormContext();
    const [teams, setTeams] = useState([]);

    useEffect(() => {
        teamsApi.getAll()
            .then(res => setTeams(res.data))
            .catch(err => console.error("Failed to load teams:", err));
    }, []);

    return (
        <div style={{ padding: '1rem', display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem' }}>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>First Name</label>
                <input {...register('firstName')} />
            </div>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Last Name</label>
                <input {...register('lastName')} />
            </div>

            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Position</label>
                <select {...register('position', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                    {POSITIONS.map((p, i) => <option key={p} value={i}>{p}</option>)}
                </select>
            </div>

            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Team</label>
                <select {...register('teamId', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                    <option value={1009}>Free Agent</option>
                    {teams.length > 0 && teams.map(t => <option key={t.id} value={t.id}>{t.name} {t.nickName}</option>)}
                </select>
            </div>

            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Jersey Number</label>
                <input type="number" {...register('jerseyNumber', { valueAsNumber: true })} />
            </div>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Age</label>
                <input type="number" {...register('age', { valueAsNumber: true })} />
            </div>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Height (in)</label>
                <input type="number" {...register('height', { valueAsNumber: true })} />
            </div>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Weight (lbs)</label>
                <input type="number" {...register('weight', { valueAsNumber: true })} />
            </div>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Years Pro</label>
                <input type="number" {...register('yearsPro', { valueAsNumber: true })} />
            </div>
        </div>
    );
}
