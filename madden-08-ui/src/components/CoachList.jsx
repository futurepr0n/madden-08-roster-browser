import React, { useState, useEffect } from 'react';
import { coachesApi, teamsApi } from '../api';
import { CoachEditorModal } from './CoachEditorModal';
import { FileRequiredPrompt } from './FileRequiredPrompt';

const POSITION_LABELS = {
    0: 'Head Coach',
    1: 'Offensive Coordinator',
    2: 'Defensive Coordinator',
    3: 'Special Teams'
};

export function CoachList({ currentFile }) {
    const [coaches, setCoaches] = useState([]);
    const [teams, setTeams] = useState({});
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [filter, setFilter] = useState('All');
    const [searchFilter, setSearchFilter] = useState('');
    const [selectedCoach, setSelectedCoach] = useState(null);
    const [refreshKey, setRefreshKey] = useState(0);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [coachesRes, teamsRes] = await Promise.all([
                    coachesApi.getAll(),
                    teamsApi.getAll()
                ]);
                setCoaches(coachesRes.data);

                const teamMap = {};
                teamsRes.data.forEach(t => {
                    teamMap[t.id] = t.nickName || t.name;
                });
                teamMap[0] = 'Free Agent';
                setTeams(teamMap);

            } catch (err) {
                setError('Failed to load data');
                console.error(err);
            } finally {
                setLoading(false);
            }
        };
        fetchData();
    }, [refreshKey]);

    const filteredCoaches = coaches.filter(c => {
        const nameMatch = c.name.toLowerCase().includes(searchFilter.toLowerCase());
        const statusMatch = filter === 'All' ||
            (filter === 'Employed' && c.teamId !== 0) ||
            (filter === 'Free Agents' && c.teamId === 0);
        return nameMatch && statusMatch;
    });

    const groupedCoaches = filteredCoaches.reduce((acc, coach) => {
        const teamId = coach.teamId;
        if (!acc[teamId]) {
            acc[teamId] = [];
        }
        acc[teamId].push(coach);
        return acc;
    }, {});

    const sortedTeams = Object.keys(groupedCoaches)
        .sort((a, b) => {
            if (a === '0') return 1;
            if (b === '0') return -1;
            return (teams[a] || '').localeCompare(teams[b] || '');
        });

    const handleSave = () => {
        setRefreshKey(prev => prev + 1);
    };

    if (loading) return <div className="p-4 text-center">Loading Coaches...</div>;
    if (error) return <div className="p-4 text-error-color">{error}</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <>
            <div className="glass-panel" style={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
                <div style={{ padding: '1rem', borderBottom: '1px solid var(--border-color)', display: 'flex', gap: '1rem', alignItems: 'center' }}>
                    <input
                        type="text"
                        placeholder="Search Coach Name..."
                        value={searchFilter}
                        onChange={(e) => setSearchFilter(e.target.value)}
                        style={{ flex: 1 }}
                    />

                    <select
                        value={filter}
                        onChange={(e) => setFilter(e.target.value)}
                        style={{
                            padding: '0.5rem',
                            background: 'rgba(0,0,0,0.2)',
                            border: '1px solid var(--border-color)',
                            color: 'var(--text-main)',
                            borderRadius: '6px',
                            minWidth: '150px'
                        }}
                    >
                        <option value="All">All Coaches</option>
                        <option value="Employed">Employed</option>
                        <option value="Free Agents">Free Agents</option>
                    </select>

                    <div style={{ alignSelf: 'center', color: 'var(--text-muted)', whiteSpace: 'nowrap' }}>
                        {filteredCoaches.length} coaches
                    </div>
                </div>

                <div style={{ flex: 1, overflow: 'auto', padding: '1rem' }}>
                    {sortedTeams.length === 0 ? (
                        <div style={{ textAlign: 'center', padding: '2rem', color: 'var(--text-muted)' }}>
                            No coaches match your filters
                        </div>
                    ) : (
                        sortedTeams.map(teamId => (
                            <div key={teamId} style={{ marginBottom: '2rem' }}>
                                <h3 style={{ marginBottom: '1rem', color: 'var(--accent-color)', display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                                    <span style={{ fontSize: '1.2rem', fontWeight: 'bold' }}>{teams[teamId] || teamId}</span>
                                    <span style={{ fontSize: '0.9rem', color: 'var(--text-muted)' }}>
                                        ({groupedCoaches[teamId].length} coach{groupedCoaches[teamId].length !== 1 ? 'es' : ''})
                                    </span>
                                </h3>
                                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(350px, 1fr))', gap: '1rem' }}>
                                    {groupedCoaches[teamId].sort((a, b) => a.position - b.position).map(coach => (
                                        <div
                                            key={coach.id}
                                            className="glass-panel"
                                            style={{
                                                padding: '1rem',
                                                cursor: 'pointer',
                                                transition: 'transform 0.2s, box-shadow 0.2s',
                                                border: '1px solid var(--glass-border)'
                                            }}
                                            onClick={() => setSelectedCoach(coach)}
                                            onMouseEnter={(e) => {
                                                e.currentTarget.style.transform = 'translateY(-2px)';
                                                e.currentTarget.style.boxShadow = '0 4px 12px rgba(0,0,0,0.3)';
                                            }}
                                            onMouseLeave={(e) => {
                                                e.currentTarget.style.transform = 'translateY(0)';
                                                e.currentTarget.style.boxShadow = 'none';
                                            }}
                                        >
                                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'start', marginBottom: '0.5rem' }}>
                                                <h4 style={{ margin: 0, fontSize: '1.1rem', fontWeight: 'bold' }}>{coach.name}</h4>
                                                <span style={{
                                                    padding: '0.25rem 0.5rem',
                                                    fontSize: '0.75rem',
                                                    borderRadius: '4px',
                                                    background: coach.teamId === 0 ? 'var(--warning-color)' : 'var(--success-color)',
                                                    color: '#000'
                                                }}>
                                                    {coach.teamId === 0 ? 'Free Agent' : 'Employed'}
                                                </span>
                                            </div>
                                            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>
                                                <div>
                                                    <span style={{ color: 'var(--text-secondary)' }}>Position:</span> {POSITION_LABELS[coach.position] || coach.position}
                                                </div>
                                                <div>
                                                    <span style={{ color: 'var(--text-secondary)' }}>Age:</span> {coach.age}
                                                </div>
                                                <div>
                                                    <span style={{ color: 'var(--text-secondary)' }}>Approval:</span> {coach.approvalRating}/99
                                                </div>
                                                <div>
                                                    <span style={{ color: 'var(--text-secondary)' }}>Salary:</span> ${coach.salary?.toLocaleString() || 0}
                                                </div>
                                            </div>
                                        </div>
                                    ))}
                                </div>
                            </div>
                        ))
                    )}
                </div>
            </div>

            {selectedCoach && (
                <CoachEditorModal
                    coach={selectedCoach}
                    onClose={() => setSelectedCoach(null)}
                    onUpdate={handleSave}
                />
            )}
        </>
        )
    );
}
