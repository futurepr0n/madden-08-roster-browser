import React, { useState, useEffect } from 'react';
import { teamsApi, draftApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';

const ROUND_NAMES = ['1st', '2nd', '3rd', '4th', '5th', '6th', '7th'];

export function DraftBoard({ currentFile }) {
    const [picks, setPicks] = useState([]);
    const [teams, setTeams] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);

    const [selectedPick, setSelectedPick] = useState(null);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [picksResponse, teamsResponse] = await Promise.all([
                    draftApi.getAll(),
                    teamsApi.getAll()
                ]);
                setPicks(picksResponse.data);
                setTeams(teamsResponse.data);
            } catch (err) {
                setError("Failed to load data");
                console.error(err);
            } finally {
                setLoading(false);
            }
        };
        fetchData();
    }, []);

    const getTeamName = (teamId) => {
        const team = teams.find(t => t.id === teamId);
        return team ? `${team.name} ${team.nickName}` : `Unknown (${teamId})`;
    };

    const getRoundPicks = (round) => {
        return picks.filter(p => p.round === round).sort((a, b) => a.pick - b.pick);
    };

    const handleSavePick = async (updatedPick) => {
        try {
            await draftApi.update(updatedPick);
            setPicks(picks.map(p => p.record === updatedPick.record ? updatedPick : p));
            setSelectedPick(null);
        } catch (err) {
            alert("Failed to save pick: " + err.message);
        }
    };

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading draft board...</div>;
    if (error) return <div className="glass-panel" style={{ padding: '2rem', color: '#e74c3c' }}>{error}</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div style={{ height: '100%', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <h2 style={{ margin: 0, fontSize: '1.5rem', fontWeight: 'bold' }}>Draft Board</h2>
                <span style={{ color: 'var(--text-muted)' }}>{picks.length} picks</span>
            </div>

            <div style={{ flex: 1, overflow: 'auto', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
                {ROUND_NAMES.map((roundName, round) => (
                    <div key={round} className="glass-panel" style={{ padding: '1rem' }}>
                        <h3 style={{ margin: '0 0 1rem 0', fontSize: '1.1rem', color: 'var(--text-muted)' }}>{roundName} Round</h3>
                        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                            <thead>
                                <tr>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.8rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Pick</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.8rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Overall</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.8rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Current Owner</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.8rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Original Owner</th>
                                    <th style={{ padding: '0.5rem', width: '80px' }}></th>
                                </tr>
                            </thead>
                            <tbody>
                                {getRoundPicks(round).map(pick => (
                                    <tr
                                        key={pick.record}
                                        style={{
                                            borderBottom: '1px solid var(--glass-border)',
                                            cursor: 'pointer',
                                            background: pick.ownerId !== pick.originalOwnerId ? 'rgba(39, 174, 96, 0.1)' : 'transparent'
                                        }}
                                        onMouseEnter={(e) => e.currentTarget.style.background = pick.ownerId !== pick.originalOwnerId ? 'rgba(39, 174, 96, 0.2)' : 'rgba(255,255,255,0.05)'}
                                        onMouseLeave={(e) => e.currentTarget.style.background = pick.ownerId !== pick.originalOwnerId ? 'rgba(39, 174, 96, 0.1)' : 'transparent'}
                                    >
                                        <td style={{ padding: '0.5rem', fontSize: '0.9rem', fontWeight: 'bold' }}>{pick.display}</td>
                                        <td style={{ padding: '0.5rem', fontSize: '0.9rem' }}>{pick.overall}</td>
                                        <td style={{ padding: '0.5rem', fontSize: '0.9rem' }}>
                                            {getTeamName(pick.ownerId)}
                                            {pick.ownerId !== pick.originalOwnerId && (
                                                <span style={{ marginLeft: '0.5rem', color: '#27ae60', fontSize: '0.8rem' }}>(Traded)</span>
                                            )}
                                        </td>
                                        <td style={{ padding: '0.5rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>{getTeamName(pick.originalOwnerId)}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'center' }}>
                                            <button
                                                onClick={() => setSelectedPick(pick)}
                                                className="btn btn-secondary"
                                                style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}
                                            >
                                                Edit
                                            </button>
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                        {getRoundPicks(round).length === 0 && (
                            <div style={{ padding: '1rem', textAlign: 'center', color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                                No picks in this round
                            </div>
                        )}
                    </div>
                ))}
            </div>

            {selectedPick && (
                <EditDraftModal
                    pick={selectedPick}
                    teams={teams}
                    onClose={() => setSelectedPick(null)}
                    onSave={handleSavePick}
                />
            )}
        </div>
        )
    );
}

function EditDraftModal({ pick, teams, onClose, onSave }) {
    const [selectedTeam, setSelectedTeam] = useState(pick.ownerId.toString());

    const handleSubmit = (e) => {
        e.preventDefault();
        const updatedPick = {
            ...pick,
            ownerId: parseInt(selectedTeam)
        };
        onSave(updatedPick);
    };

    return (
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
                width: '400px',
                padding: '2rem',
                borderRadius: '12px',
                display: 'flex',
                flexDirection: 'column',
                gap: '1.5rem'
            }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <h2 style={{ margin: 0, fontSize: '1.5rem' }}>Edit Draft Pick</h2>
                    <button
                        onClick={onClose}
                        style={{
                            background: 'rgba(231, 76, 60, 0.2)',
                            color: '#e74c3c',
                            border: 'none',
                            padding: '0.5rem 1rem',
                            borderRadius: '6px',
                            cursor: 'pointer',
                            fontSize: '1rem'
                        }}
                    >
                        ×
                    </button>
                </div>

                <div className="glass-panel" style={{ padding: '1rem', background: 'rgba(0,0,0,0.2)' }}>
                    <div style={{ fontSize: '0.9rem', display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem' }}>
                        <div><strong>Pick:</strong> {pick.display}</div>
                        <div><strong>Overall:</strong> {pick.overall}</div>
                        <div><strong>Original Owner:</strong> {teams.find(t => t.id === pick.originalOwnerId)?.name} {teams.find(t => t.id === pick.originalOwnerId)?.nickName}</div>
                        <div><strong>Current Owner:</strong> {teams.find(t => t.id === pick.ownerId)?.name} {teams.find(t => t.id === pick.ownerId)?.nickName}</div>
                    </div>
                </div>

                <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
                    <div>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>New Owner</label>
                        <select
                            value={selectedTeam}
                            onChange={(e) => setSelectedTeam(e.target.value)}
                            required
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        >
                            {teams.map(t => (
                                <option key={t.id} value={t.id}>{t.name} {t.nickName}</option>
                            ))}
                        </select>
                    </div>

                    <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '1rem', marginTop: '1rem' }}>
                        <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
                        <button type="submit" className="btn">Save Changes</button>
                    </div>
                </form>
            </div>
        </div>
    );
}
