import React, { useState, useEffect } from 'react';
import { teamsApi, citiesApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';

export function Relocation({ currentFile }) {
    const [teams, setTeams] = useState([]);
    const [cities, setCities] = useState([]);
    const [loading, setLoading] = useState(true);
    const [relocatingTeam, setRelocatingTeam] = useState(null);
    const [selectedCity, setSelectedCity] = useState(null);
    const [saving, setSaving] = useState(false);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [teamsRes, citiesRes] = await Promise.all([
                    teamsApi.getAll(),
                    citiesApi.getAll()
                ]);
                setTeams(teamsRes.data.filter(t => t.type !== 3));
                setCities(citiesRes.data.sort((a, b) => a.name.localeCompare(b.name)));
            } catch (err) {
                console.error("Failed to load relocation data", err);
            } finally {
                setLoading(false);
            }
        };
        fetchData();
    }, []);

    const handleRelocate = (team) => {
        setRelocatingTeam(team);
        setSelectedCity(team.cityId.toString());
    };

    const handleConfirm = async () => {
        if (!relocatingTeam || !selectedCity) return;
        setSaving(true);
        try {
            const updated = { ...relocatingTeam, cityId: parseInt(selectedCity) };
            await teamsApi.update(updated);
            setTeams(teams.map(t => t.id === relocatingTeam.id ? updated : t));
            setRelocatingTeam(null);
            alert(`${updated.name} ${updated.nickName} relocated successfully!`);
        } catch (err) {
            alert("Failed to relocate: " + err.message);
        } finally {
            setSaving(false);
        }
    };

    const getCityName = (cityId) => {
        const city = cities.find(c => c.id === cityId);
        return city?.name || 'Unknown City';
    };

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading relocation data...</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
            <div className="glass-panel" style={{ padding: '1.5rem', marginBottom: '1rem' }}>
                <h1 style={{ margin: 0 }}>Team Relocation</h1>
                <div style={{ color: 'var(--text-muted)', marginTop: '0.5rem' }}>
                    Move teams to different cities
                </div>
            </div>

            <div className="glass-panel" style={{ flex: 1, padding: '1.5rem', overflow: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                    <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)' }}>
                        <tr>
                            <th style={{ padding: '1rem', textAlign: 'left', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Team</th>
                            <th style={{ padding: '1rem', textAlign: 'left', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Current City</th>
                            <th style={{ padding: '1rem', textAlign: 'left', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Action</th>
                        </tr>
                    </thead>
                    <tbody>
                        {teams.map(team => (
                            <tr key={team.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                <td style={{ padding: '1rem', fontWeight: 'bold' }}>
                                    {team.name} {team.nickName}
                                </td>
                                <td style={{ padding: '1rem' }}>
                                    {getCityName(team.cityId)}
                                </td>
                                <td style={{ padding: '1rem' }}>
                                    <button
                                        className="btn"
                                        onClick={() => handleRelocate(team)}
                                    >
                                        Relocate
                                    </button>
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>

            {relocatingTeam && (
                <div style={{ 
                    position: 'fixed', 
                    top: 0, 
                    left: 0, 
                    right: 0, 
                    bottom: 0, 
                    background: 'rgba(0,0,0,0.8)', 
                    display: 'flex', 
                    justifyContent: 'center', 
                    alignItems: 'center', 
                    zIndex: 1000 
                }}>
                    <div className="glass-panel" style={{ 
                        width: '500px', 
                        padding: '2rem',
                        borderRadius: '12px'
                    }}>
                        <h2 style={{ marginTop: 0 }}>Relocate Team</h2>
                        
                        <div style={{ marginBottom: '1.5rem', padding: '1rem', background: 'rgba(0,0,0,0.2)', borderRadius: '6px' }}>
                            <div style={{ fontSize: '0.85rem', color: 'var(--text-muted)', marginBottom: '0.25rem' }}>Selected Team</div>
                            <div style={{ fontSize: '1.25rem', fontWeight: 'bold' }}>
                                {relocatingTeam.name} {relocatingTeam.nickName}
                            </div>
                            <div style={{ color: 'var(--text-muted)' }}>
                                Currently in: {getCityName(relocatingTeam.cityId)}
                            </div>
                        </div>

                        <div style={{ marginBottom: '1.5rem' }}>
                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>
                                Select New City
                            </label>
                            <select
                                value={selectedCity}
                                onChange={(e) => setSelectedCity(e.target.value)}
                                style={{ 
                                    width: '100%', 
                                    padding: '0.75rem',
                                    background: 'rgba(0,0,0,0.2)',
                                    border: '1px solid var(--border-color)',
                                    color: 'var(--text-main)',
                                    borderRadius: '6px',
                                    maxHeight: '200px',
                                    overflow: 'auto'
                                }}
                            >
                                {cities.map(city => (
                                    <option key={city.id} value={city.id}>
                                        {city.name}, {city.state}
                                    </option>
                                ))}
                            </select>
                        </div>

                        <div style={{ display: 'flex', gap: '0.75rem' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => setRelocatingTeam(null)}
                                style={{ flex: 1 }}
                            >
                                Cancel
                            </button>
                            <button
                                className="btn"
                                onClick={handleConfirm}
                                disabled={saving}
                                style={{ flex: 1 }}
                            >
                                {saving ? 'Relocating...' : 'Confirm Relocation'}
                            </button>
                        </div>
                    </div>
                </div>
            )}
        </div>
        )
    );
}
