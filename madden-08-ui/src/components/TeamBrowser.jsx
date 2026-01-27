import React, { useState, useEffect } from 'react';
import { teamsApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';

const POSITION_GROUPS = {
  QB: { name: 'Quarterbacks', color: '#e74c3c' },
  RB: { name: 'Running Backs', color: '#e67e22' },
  RC: { name: 'Receivers', color: '#f39c12' },
  OL: { name: 'Offensive Linemen', color: '#27ae60' },
  DL: { name: 'Defensive Linemen', color: '#2980b9' },
  LB: { name: 'Linebackers', color: '#8e44ad' },
  DB: { name: 'Defensive Backs', color: '#1abc9c' },
  ST: { name: 'Special Teams', color: '#95a5a6' }
};

const CONFERENCES = ['All', 'AFC', 'NFC'];

const DIVISIONS = ['All', 'AFC North', 'AFC South', 'AFC East', 'AFC West', 'NFC North', 'NFC South', 'NFC East', 'NFC West'];

const DIVISION_MAP = {
  0: 'AFC North',
  1: 'AFC South',
  2: 'AFC East',
  3: 'AFC West',
  4: 'NFC North',
  5: 'NFC South',
  6: 'NFC East',
  7: 'NFC West',
  31: 'None'
};

const CONFERENCE_MAP = {
  0: 'AFC',
  1: 'NFC',
  3: 'None'
};

const POSITION_NAMES = ['QB', 'HB', 'FB', 'WR', 'TE', 'LT', 'LG', 'C', 'RG', 'RT', 'LE', 'RE', 'DT', 'LOLB', 'MLB', 'ROLB', 'CB', 'FS', 'SS', 'K', 'P'];

const POSITION_TO_GROUP = {
  0: 'QB',
  1: 'RB',
  2: 'RB',
  3: 'RC',
  4: 'RC',
  5: 'OL',
  6: 'OL',
  7: 'OL',
  8: 'OL',
  9: 'OL',
  10: 'DL',
  11: 'DL',
  12: 'DL',
  13: 'LB',
  14: 'LB',
  15: 'LB',
  16: 'DB',
  17: 'DB',
  18: 'DB',
  19: 'ST',
  20: 'ST'
};

export function TeamBrowser({ currentFile }) {
    const [teams, setTeams] = useState([]);
    const [filteredTeams, setFilteredTeams] = useState([]);
    const [selectedTeam, setSelectedTeam] = useState(null);
    const [teamSummary, setTeamSummary] = useState(null);
    const [teamRoster, setTeamRoster] = useState(null);
    const [selectedPositionGroup, setSelectedPositionGroup] = useState(null);
    const [loading, setLoading] = useState(true);
    const [loadingSummary, setLoadingSummary] = useState(false);
    const [loadingRoster, setLoadingRoster] = useState(false);
    const [error, setError] = useState(null);
    const [filter, setFilter] = useState('');
    const [selectedConference, setSelectedConference] = useState('All');
    const [selectedDivision, setSelectedDivision] = useState('All');
    const [sortBy, setSortBy] = useState('name');
    const [showModal, setShowModal] = useState(false);
    const [editingTeam, setEditingTeam] = useState(false);
    const [teamEdit, setTeamEdit] = useState({ name: '', nickName: '', shortName: '' });
    const [savingTeam, setSavingTeam] = useState(false);

    useEffect(() => {
        const fetchTeams = async () => {
            try {
                setLoading(true);
                const response = await teamsApi.getAll();
                setTeams(response.data);
            } catch (err) {
                setError("Failed to load teams");
                console.error(err);
            } finally {
                setLoading(false);
            }
        };
        fetchTeams();
    }, []);

    useEffect(() => {
        let filtered = teams.filter(t => {
            const nameMatch = `${t.name} ${t.nickName}`.toLowerCase().includes(filter.toLowerCase());
            const teamConference = CONFERENCE_MAP[t.conference] || 'None';
            const teamDivision = DIVISION_MAP[t.division] || 'None';
            const conferenceMatch = selectedConference === 'All' || teamConference === selectedConference;
            const divisionMatch = selectedDivision === 'All' || teamDivision === selectedDivision;
            return nameMatch && conferenceMatch && divisionMatch;
        });

        filtered.sort((a, b) => {
            switch (sortBy) {
                case 'overall':
                    return (b.teamOverall || 0) - (a.teamOverall || 0);
                case 'capSpace':
                    return b.salaryCap - a.salaryCap;
                default:
                    return (a.nickName || a.name).localeCompare(b.nickName || b.name);
            }
        });

        setFilteredTeams(filtered);
    }, [teams, filter, selectedConference, selectedDivision, sortBy]);

    const getCapStatus = (team) => {
        const capSpace = team.salaryCap;
        if (capSpace > 10) return { status: 'Good', color: '#27ae60' };
        if (capSpace > 0) return { status: 'Tight', color: '#f39c12' };
        return { status: 'Over', color: '#c0392b' };
    };

    const handleTeamClick = async (team) => {
        setSelectedTeam(team);
        setSelectedPositionGroup(null);
        setEditingTeam(false);
        setTeamEdit({ name: team.name, nickName: team.nickName, shortName: team.shortName });
        setShowModal(true);
        setLoadingSummary(true);
        setLoadingRoster(true);
        try {
            const [summaryResponse, rosterResponse] = await Promise.all([
                teamsApi.getSummary(team.id),
                teamsApi.getRoster(team.id)
            ]);
            setTeamSummary(summaryResponse.data);
            setTeamRoster(rosterResponse.data);
        } catch (err) {
            console.error("Failed to load team summary/roster", err);
            setTeamSummary(null);
            setTeamRoster(null);
        } finally {
            setLoadingSummary(false);
            setLoadingRoster(false);
        }
    };

    const handlePositionGroupClick = (group) => {
        setSelectedPositionGroup(selectedPositionGroup === group ? null : group);
    };

    const getPlayersByPositionGroup = (group) => {
        if (!teamRoster) return [];
        return teamRoster.filter(p => POSITION_TO_GROUP[p.position] === group);
    };

    const handleTeamEditSave = async () => {
        if (!selectedTeam) return;
        setSavingTeam(true);
        try {
            const updated = { 
                ...selectedTeam, 
                name: teamEdit.name, 
                nickName: teamEdit.nickName, 
                shortName: teamEdit.shortName 
            };
            await teamsApi.update(updated);
            setSelectedTeam(updated);
            setTeams(teams.map(t => t.id === selectedTeam.id ? updated : t));
            setEditingTeam(false);
        } catch (err) {
            alert("Failed to save team: " + err.message);
        } finally {
            setSavingTeam(false);
        }
    };

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading teams...</div>;
    if (error) return <div className="glass-panel" style={{ padding: '2rem', color: '#e74c3c' }}>{error}</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div style={{ display: 'flex', height: '100%', gap: '1rem' }}>
            <div className="glass-panel" style={{ width: '280px', padding: '1.5rem', display: 'flex', flexDirection: 'column', gap: '1.5rem' }}>
                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>Conference</label>
                    <select
                        value={selectedConference}
                        onChange={(e) => setSelectedConference(e.target.value)}
                        style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                    >
                        {CONFERENCES.map(c => <option key={c} value={c}>{c}</option>)}
                    </select>
                </div>

                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>Division</label>
                    <select
                        value={selectedDivision}
                        onChange={(e) => setSelectedDivision(e.target.value)}
                        style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                    >
                        {DIVISIONS.map(d => <option key={d} value={d}>{d}</option>)}
                    </select>
                </div>

                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>Sort By</label>
                    <select
                        value={sortBy}
                        onChange={(e) => setSortBy(e.target.value)}
                        style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                    >
                        <option value="name">Name</option>
                        <option value="overall">Overall</option>
                        <option value="capSpace">Cap Space</option>
                    </select>
                </div>

                <div style={{ marginTop: 'auto' }}>
                    <div style={{ color: 'var(--text-muted)', fontSize: '0.9rem' }}>Showing {filteredTeams.length} teams</div>
                </div>
            </div>

            <div className="glass-panel" style={{ flex: 1, padding: '1.5rem' }}>
                <div style={{ marginBottom: '1.5rem' }}>
                    <input
                        type="text"
                        placeholder="Search teams..."
                        value={filter}
                        onChange={(e) => setFilter(e.target.value)}
                        style={{ width: '100%', padding: '0.75rem 1rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px', fontSize: '1rem' }}
                    />
                </div>

                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: '1rem', overflow: 'auto', maxHeight: 'calc(100vh - 200px)' }}>
                    {filteredTeams.map(team => {
                        const capStatus = getCapStatus(team);
                        const teamConference = CONFERENCE_MAP[team.conference] || 'None';
                        const teamDivision = DIVISION_MAP[team.division] || 'None';

                        return (
                            <div
                                key={team.id}
                                onClick={() => handleTeamClick(team)}
                                style={{
                                    background: 'rgba(255,255,255,0.05)',
                                    border: '1px solid var(--border-color)',
                                    borderRadius: '8px',
                                    padding: '1rem',
                                    cursor: 'pointer',
                                    transition: 'transform 0.2s, box-shadow 0.2s',
                                    position: 'relative'
                                }}
                                onMouseEnter={(e) => e.currentTarget.style.transform = 'translateY(-2px)'}
                                onMouseLeave={(e) => e.currentTarget.style.transform = 'none'}
                            >
                                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', marginBottom: '0.75rem' }}>
                                    <div style={{ fontSize: '1.1rem', fontWeight: 'bold' }}>{team.name} {team.nickName}</div>
                                </div>

                                <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '0.75rem', flexWrap: 'wrap' }}>
                                    <span style={{ background: 'rgba(52, 152, 219, 0.2)', color: '#3498db', padding: '0.25rem 0.5rem', borderRadius: '4px', fontSize: '0.75rem' }}>{teamConference}</span>
                                    <span style={{ background: 'rgba(155, 89, 182, 0.2)', color: '#9b59b6', padding: '0.25rem 0.5rem', borderRadius: '4px', fontSize: '0.75rem' }}>{teamDivision}</span>
                                </div>

                                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', borderRadius: '4px' }}>
                                    <span style={{ fontSize: '0.85rem', color: 'var(--text-muted)' }}>Cap Space:</span>
                                    <span style={{ color: capStatus.color, fontWeight: 'bold', fontSize: '0.85rem' }}>${team.salaryCap}M</span>
                                </div>

                                <div style={{ marginTop: '0.75rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                                    Click to view details
                                </div>
                            </div>
                        );
                    })}
                </div>
            </div>

            {showModal && selectedTeam && (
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
                        width: '90%', 
                        maxWidth: '900px', 
                        maxHeight: '90vh', 
                        overflow: 'auto', 
                        padding: '2rem',
                        borderRadius: '12px'
                    }}>
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1.5rem' }}>
                            <div style={{ flex: 1 }}>
                                {editingTeam ? (
                                    <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                                        <input
                                            type="text"
                                            value={teamEdit.name}
                                            onChange={(e) => setTeamEdit({ ...teamEdit, name: e.target.value })}
                                            style={{ 
                                                padding: '0.5rem',
                                                background: 'rgba(0,0,0,0.2)',
                                                border: '1px solid var(--border-color)',
                                                color: 'var(--text-main)',
                                                borderRadius: '4px',
                                                fontSize: '1.25rem',
                                                fontWeight: 'bold',
                                                width: '150px'
                                            }}
                                            placeholder="Name"
                                        />
                                        <input
                                            type="text"
                                            value={teamEdit.nickName}
                                            onChange={(e) => setTeamEdit({ ...teamEdit, nickName: e.target.value })}
                                            style={{ 
                                                padding: '0.5rem',
                                                background: 'rgba(0,0,0,0.2)',
                                                border: '1px solid var(--border-color)',
                                                color: 'var(--text-main)',
                                                borderRadius: '4px',
                                                fontSize: '1.25rem',
                                                fontWeight: 'bold',
                                                flex: 1
                                            }}
                                            placeholder="Nickname"
                                        />
                                        <input
                                            type="text"
                                            value={teamEdit.shortName}
                                            onChange={(e) => setTeamEdit({ ...teamEdit, shortName: e.target.value })}
                                            style={{ 
                                                padding: '0.5rem',
                                                background: 'rgba(0,0,0,0.2)',
                                                border: '1px solid var(--border-color)',
                                                color: 'var(--text-main)',
                                                borderRadius: '4px',
                                                fontSize: '1.25rem',
                                                fontWeight: 'bold',
                                                width: '80px'
                                            }}
                                            placeholder="Abbr"
                                        />
                                    </div>
                                ) : (
                                    <h2 style={{ margin: 0, fontSize: '1.75rem' }}>
                                        {selectedTeam.name} {selectedTeam.nickName}
                                    </h2>
                                )}
                            </div>
                            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                                {editingTeam ? (
                                    <>
                                        <button 
                                            className="btn"
                                            onClick={handleTeamEditSave}
                                            disabled={savingTeam}
                                            style={{ padding: '0.5rem 1rem', fontSize: '0.9rem' }}
                                        >
                                            {savingTeam ? 'Saving...' : 'Save'}
                                        </button>
                                        <button 
                                            className="btn btn-secondary"
                                            onClick={() => {
                                                setEditingTeam(false);
                                                setTeamEdit({ name: selectedTeam.name, nickName: selectedTeam.nickName, shortName: selectedTeam.shortName });
                                            }}
                                            style={{ padding: '0.5rem 1rem', fontSize: '0.9rem' }}
                                        >
                                            Cancel
                                        </button>
                                    </>
                                ) : (
                                    <button 
                                        className="btn btn-secondary"
                                        onClick={() => setEditingTeam(true)}
                                        style={{ padding: '0.5rem 1rem', fontSize: '0.9rem' }}
                                    >
                                        Edit Team
                                    </button>
                                )}
                                <button 
                                    onClick={() => setShowModal(false)}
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
                        </div>

                        {loadingSummary ? (
                            <div style={{ textAlign: 'center', padding: '2rem' }}>Loading team details...</div>
                        ) : teamSummary ? (
                            <div>
                                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: '1rem', marginBottom: '1.5rem' }}>
                                    <div style={{ background: 'rgba(0,0,0,0.2)', padding: '1rem', borderRadius: '8px' }}>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem', marginBottom: '0.25rem' }}>Overall Rating</div>
                                        <div style={{ fontSize: '2rem', fontWeight: 'bold', color: '#27ae60' }}>{teamSummary.teamOverall}</div>
                                    </div>
                                    <div style={{ background: 'rgba(0,0,0,0.2)', padding: '1rem', borderRadius: '8px' }}>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem', marginBottom: '0.25rem' }}>Total Players</div>
                                        <div style={{ fontSize: '1.5rem', fontWeight: 'bold' }}>{teamSummary.totalPlayers}</div>
                                    </div>
                                    <div style={{ background: 'rgba(0,0,0,0.2)', padding: '1rem', borderRadius: '8px' }}>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem', marginBottom: '0.25rem' }}>Cap Space</div>
                                        <div style={{ fontSize: '1.5rem', fontWeight: 'bold', color: selectedTeam.salaryCap > 0 ? '#27ae60' : '#e74c3c' }}>${selectedTeam.salaryCap}M</div>
                                    </div>
                                </div>

                                <div style={{ marginBottom: '1.5rem' }}>
                                    <h3 style={{ fontSize: '1.25rem', marginBottom: '1rem' }}>Position Breakdown</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(120px, 1fr))', gap: '0.75rem' }}>
                                        {Object.entries(teamSummary.positionBreakdown).map(([group, count]) => (
                                            <div 
                                                key={group} 
                                                onClick={() => handlePositionGroupClick(group)}
                                                style={{ 
                                                    background: selectedPositionGroup === group ? `${POSITION_GROUPS[group]?.color || '#7f8c8d'}66` : `${POSITION_GROUPS[group]?.color || '#7f8c8d'}33`, 
                                                    border: `1px solid ${POSITION_GROUPS[group]?.color || '#7f8c8d'}`, 
                                                    padding: '0.75rem', 
                                                    borderRadius: '6px', 
                                                    textAlign: 'center',
                                                    cursor: 'pointer',
                                                    transition: 'transform 0.2s, background 0.2s'
                                                }}
                                                onMouseEnter={(e) => e.currentTarget.style.transform = 'scale(1.05)'}
                                                onMouseLeave={(e) => e.currentTarget.style.transform = 'none'}
                                            >
                                                <div style={{ fontSize: '1.5rem', fontWeight: 'bold', color: POSITION_GROUPS[group]?.color || '#7f8c8d' }}>{count}</div>
                                                <div style={{ fontSize: '0.75rem', color: 'var(--text-muted)' }}>{POSITION_GROUPS[group]?.name || group}</div>
                                            </div>
                                        ))}
                                    </div>
                                </div>

                                {selectedPositionGroup && (
                                    <div style={{ marginBottom: '1.5rem' }}>
                                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem' }}>
                                            <h3 style={{ fontSize: '1.25rem', margin: 0 }}>
                                                {POSITION_GROUPS[selectedPositionGroup]?.name || selectedPositionGroup}
                                            </h3>
                                            <button 
                                                onClick={() => setSelectedPositionGroup(null)}
                                                className="btn btn-secondary"
                                                style={{ fontSize: '0.85rem', padding: '0.25rem 0.75rem' }}
                                            >
                                                × Clear
                                            </button>
                                        </div>
                                        {loadingRoster ? (
                                            <div style={{ textAlign: 'center', padding: '1rem', color: 'var(--text-muted)' }}>Loading players...</div>
                                        ) : (
                                            <div style={{ background: 'rgba(0,0,0,0.2)', borderRadius: '8px', padding: '1rem', maxHeight: '300px', overflow: 'auto' }}>
                                                <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                                                    <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)' }}>
                                                        <tr>
                                                            <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>#</th>
                                                            <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Name</th>
                                                            <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Pos</th>
                                                            <th style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>OVR</th>
                                                            <th style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Age</th>
                                                        </tr>
                                                    </thead>
                                                    <tbody>
                                                        {getPlayersByPositionGroup(selectedPositionGroup).map((player) => (
                                                            <tr key={player.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                                                <td style={{ padding: '0.75rem', fontSize: '0.9rem' }}>{player.jerseyNumber || '-'}</td>
                                                                <td style={{ padding: '0.75rem', fontSize: '0.9rem', fontWeight: '500' }}>{player.firstName} {player.lastName}</td>
                                                                <td style={{ padding: '0.75rem', fontSize: '0.9rem' }}>{POSITION_NAMES[player.position] || player.position}</td>
                                                                <td style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.9rem', fontWeight: 'bold', color: player.attributes.ovr >= 90 ? '#27ae60' : player.attributes.ovr >= 80 ? '#f39c12' : player.attributes.ovr >= 70 ? '#e67e22' : '#c0392b' }}>{player.attributes.ovr}</td>
                                                                <td style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.9rem' }}>{player.age}</td>
                                                            </tr>
                                                        ))}
                                                    </tbody>
                                                </table>
                                                {getPlayersByPositionGroup(selectedPositionGroup).length === 0 && (
                                                    <div style={{ padding: '2rem', textAlign: 'center', color: 'var(--text-muted)' }}>
                                                        No players found for this position
                                                    </div>
                                                )}
                                            </div>
                                        )}
                                    </div>
                                )}

                                <div style={{ marginBottom: '1.5rem' }}>
                                    <h3 style={{ fontSize: '1.25rem', marginBottom: '1rem' }}>Top Players</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(250px, 1fr))', gap: '0.75rem' }}>
                                        {teamSummary.topPlayers.map((player, idx) => (
                                            <div key={player.id} style={{ 
                                                background: 'rgba(255,255,255,0.05)', 
                                                padding: '1rem', 
                                                borderRadius: '6px', 
                                                border: '1px solid var(--border-color)',
                                                display: 'flex',
                                                justifyContent: 'space-between',
                                                alignItems: 'center'
                                            }}>
                                                <div>
                                                    <div style={{ fontWeight: 'bold', marginBottom: '0.25rem' }}>
                                                        {idx + 1}. {player.firstName} {player.lastName}
                                                    </div>
                                                    <div style={{ fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                                                        {POSITION_NAMES[player.position] || player.position}
                                                    </div>
                                                </div>
                                                <div style={{ 
                                                    fontSize: '1.5rem', 
                                                    fontWeight: 'bold', 
                                                    color: player.attributes.ovr >= 90 ? '#27ae60' : player.attributes.ovr >= 80 ? '#f39c12' : player.attributes.ovr >= 70 ? '#e67e22' : '#c0392b' 
                                                }}>
                                                    {player.attributes.ovr}
                                                </div>
                                            </div>
                                        ))}
                                    </div>
                                </div>
                            </div>
                        ) : (
                            <div style={{ textAlign: 'center', color: 'var(--text-muted)' }}>Failed to load team summary</div>
                        )}
                    </div>
                </div>
            )}
        </div>
        )
    );
}
