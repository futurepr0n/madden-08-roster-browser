import React, { useState, useEffect } from 'react';
import { playersApi, teamsApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';

const POSITION_NAMES = ['QB', 'HB', 'FB', 'WR', 'TE', 'LT', 'LG', 'C', 'RG', 'RT', 'LE', 'RE', 'DT', 'LOLB', 'MLB', 'ROLB', 'CB', 'FS', 'SS', 'K', 'P'];

export function FreeAgency({ currentFile }) {
    const [players, setPlayers] = useState([]);
    const [teams, setTeams] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);

    const [searchFilter, setSearchFilter] = useState('');
    const [searchPosition, setSearchPosition] = useState('');
    const [searchAge, setSearchAge] = useState('');

    const [selectedPlayer, setSelectedPlayer] = useState(null);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [playersResponse, teamsResponse] = await Promise.all([
                    playersApi.getAll(),
                    teamsApi.getAll()
                ]);
                const freeAgents = playersResponse.data.filter(p => p.teamId === 1009);
                setPlayers(freeAgents);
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

    const getFilteredPlayers = () => {
        let filtered = players;
        if (searchFilter) {
            filtered = filtered.filter(p =>
                `${p.firstName} ${p.lastName}`.toLowerCase().includes(searchFilter.toLowerCase())
            );
        }
        if (searchPosition !== '') {
            filtered = filtered.filter(p => p.position == parseInt(searchPosition));
        }
        if (searchAge) {
            filtered = filtered.filter(p => p.age == parseInt(searchAge));
        }
        return filtered.sort((a, b) => b.attributes.ovr - a.attributes.ovr);
    };

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading players...</div>;
    if (error) return <div className="glass-panel" style={{ padding: '2rem', color: '#e74c3c' }}>{error}</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div style={{ height: '100%', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <h2 style={{ margin: 0, fontSize: '1.5rem', fontWeight: 'bold' }}>Free Agency</h2>
                <span style={{ color: 'var(--text-muted)' }}>{players.length} free agents</span>
            </div>

            <div className="glass-panel" style={{ padding: '1rem' }}>
                <div style={{ display: 'flex', gap: '1rem' }}>
                    <div style={{ flex: 1 }}>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Search by name</label>
                        <input
                            type="text"
                            placeholder="Player name..."
                            value={searchFilter}
                            onChange={(e) => setSearchFilter(e.target.value)}
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        />
                    </div>
                    <div style={{ width: '150px' }}>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Position</label>
                        <select
                            value={searchPosition}
                            onChange={(e) => setSearchPosition(e.target.value)}
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        >
                            <option value="">All Positions</option>
                            {POSITION_NAMES.map((pos, idx) => (
                                <option key={idx} value={idx}>{pos}</option>
                            ))}
                        </select>
                    </div>
                    <div style={{ width: '100px' }}>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Age</label>
                        <input
                            type="number"
                            placeholder="Age"
                            value={searchAge}
                            onChange={(e) => setSearchAge(e.target.value)}
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        />
                    </div>
                </div>
            </div>

            <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                    <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)' }}>
                        <tr>
                            <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Name</th>
                            <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Pos</th>
                            <th style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>OVR</th>
                            <th style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Age</th>
                            <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Contract</th>
                            <th style={{ padding: '0.75rem', width: '100px' }}></th>
                        </tr>
                    </thead>
                    <tbody>
                        {getFilteredPlayers().map(player => (
                            <tr
                                key={player.id}
                                style={{
                                    borderBottom: '1px solid var(--glass-border)',
                                    cursor: 'pointer',
                                    transition: 'background 0.2s'
                                }}
                                onMouseEnter={(e) => e.currentTarget.style.background = 'rgba(255,255,255,0.05)'}
                                onMouseLeave={(e) => e.currentTarget.style.background = 'transparent'}
                            >
                                <td style={{ padding: '0.75rem', fontSize: '0.9rem', fontWeight: '500' }}>{player.firstName} {player.lastName}</td>
                                <td style={{ padding: '0.75rem', fontSize: '0.9rem' }}>{POSITION_NAMES[player.position] || player.position}</td>
                                <td style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.9rem', fontWeight: 'bold', color: player.attributes.ovr >= 90 ? '#27ae60' : player.attributes.ovr >= 80 ? '#f39c12' : player.attributes.ovr >= 70 ? '#e67e22' : '#c0392b' }}>{player.attributes.ovr}</td>
                                <td style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.9rem' }}>{player.age}</td>
                                <td style={{ padding: '0.75rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>
                                    {player.contract.totalSalary > 0 ? `${player.contract.length} yr / $${(player.contract.totalSalary / 1000000).toFixed(1)}M` : 'No contract'}
                                </td>
                                <td style={{ padding: '0.75rem', textAlign: 'center' }}>
                                    <button
                                        onClick={() => setSelectedPlayer(player)}
                                        className="btn"
                                        style={{ fontSize: '0.8rem', padding: '0.4rem 0.8rem' }}
                                    >
                                        Sign
                                    </button>
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
                {getFilteredPlayers().length === 0 && (
                    <div style={{ padding: '2rem', textAlign: 'center', color: 'var(--text-muted)' }}>
                        No free agents found
                    </div>
                )}
            </div>

            {selectedPlayer && (
                <SignPlayerModal
                    player={selectedPlayer}
                    teams={teams}
                    onClose={() => setSelectedPlayer(null)}
                    onUpdate={() => {
                        const fetchData = async () => {
                            try {
                                const playersResponse = await playersApi.getAll();
                                const freeAgents = playersResponse.data.filter(p => p.teamId === 1009);
                                setPlayers(freeAgents);
                            } catch (err) {
                                console.error(err);
                            }
                        };
                        fetchData();
                        setSelectedPlayer(null);
                    }}
                />
            )}
        </div>
        )
    );
}

function SignPlayerModal({ player, teams, onClose, onUpdate }) {
    const [selectedTeam, setSelectedTeam] = useState('');
    const [salary, setSalary] = useState(0);
    const [years, setYears] = useState(1);
    const [bonus, setBonus] = useState(0);
    const [saving, setSaving] = useState(false);

    const handleSubmit = async (e) => {
        e.preventDefault();
        if (!selectedTeam) return;

        try {
            setSaving(true);

            const salaries = [];
            const yearlySalary = Math.floor(salary / years);
            const yearlyBonus = Math.floor(bonus / years);

            for (let i = 1; i <= 7; i++) {
                salaries.push({
                    year: i,
                    salary: i <= years ? yearlySalary : 0,
                    bonus: i <= years ? yearlyBonus : 0
                });
            }

            const updatedPlayer = {
                ...player,
                teamId: parseInt(selectedTeam),
                contract: {
                    totalSalary: salary,
                    totalBonus: bonus,
                    length: years,
                    yearsLeft: years,
                    salaries
                }
            };

            await playersApi.update(updatedPlayer);
            onUpdate();
        } catch (err) {
            alert("Failed to sign player: " + err.message);
        } finally {
            setSaving(false);
        }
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
                width: '500px',
                maxHeight: '80vh',
                overflow: 'auto',
                padding: '2rem',
                borderRadius: '12px',
                display: 'flex',
                flexDirection: 'column',
                gap: '1.5rem'
            }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <h2 style={{ margin: 0, fontSize: '1.5rem' }}>Sign Player</h2>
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
                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem', fontSize: '0.9rem' }}>
                        <div><strong>Name:</strong> {player.firstName} {player.lastName}</div>
                        <div><strong>Position:</strong> {POSITION_NAMES[player.position]}</div>
                        <div><strong>OVR:</strong> {player.attributes.ovr}</div>
                        <div><strong>Age:</strong> {player.age}</div>
                        <div><strong>Height:</strong> {player.heightDisplay}</div>
                        <div><strong>Weight:</strong> {player.weight} lbs</div>
                    </div>
                </div>

                <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
                    <div>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Team</label>
                        <select
                            value={selectedTeam}
                            onChange={(e) => setSelectedTeam(e.target.value)}
                            required
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        >
                            <option value="">Select a team...</option>
                            {teams.map(t => (
                                <option key={t.id} value={t.id}>{t.name} {t.nickName}</option>
                            ))}
                        </select>
                    </div>

                    <div>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Total Salary ($)</label>
                        <input
                            type="number"
                            min="0"
                            step="10000"
                            value={salary || ''}
                            onChange={(e) => setSalary(parseInt(e.target.value) || 0)}
                            required
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        />
                    </div>

                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem' }}>
                        <div>
                            <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Years (1-7)</label>
                            <input
                                type="number"
                                min="1"
                                max="7"
                                value={years}
                                onChange={(e) => setYears(Math.min(7, Math.max(1, parseInt(e.target.value) || 1)))}
                                required
                                style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                            />
                        </div>
                        <div>
                            <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Total Bonus ($)</label>
                            <input
                                type="number"
                                min="0"
                                step="10000"
                                value={bonus || ''}
                                onChange={(e) => setBonus(parseInt(e.target.value) || 0)}
                                style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                            />
                        </div>
                    </div>

                    <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '1rem', marginTop: '1rem' }}>
                        <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
                        <button type="submit" className="btn" disabled={saving || !selectedTeam}>
                            {saving ? 'Signing...' : 'Sign Player'}
                        </button>
                    </div>
                </form>
            </div>
        </div>
    );
}
