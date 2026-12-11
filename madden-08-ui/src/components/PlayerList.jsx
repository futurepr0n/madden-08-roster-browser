import React, { useState, useEffect, useRef } from 'react';
import { playersApi, teamsApi, portraitApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';
import { getRoleName, getRoleColor, ROLE_NONE } from '../utils/roleNames';

const POSITIONS = ['QB', 'HB', 'FB', 'WR', 'TE', 'LT', 'LG', 'C', 'RG', 'RT', 'LE', 'RE', 'DT', 'LOLB', 'MLB', 'ROLB', 'CB', 'FS', 'SS', 'K', 'P'];

function PlayerPortrait({ portraitId, size = 36 }) {
    const [error, setError] = useState(false);
    if (error || !portraitId) {
        return (
            <div style={{
                width: size, height: size, borderRadius: '50%',
                background: 'rgba(255,255,255,0.08)', display: 'flex',
                alignItems: 'center', justifyContent: 'center',
                fontSize: size * 0.4, color: 'var(--text-muted)', flexShrink: 0
            }}>?</div>
        );
    }
    return (
        <img
            src={portraitApi.getUrl(portraitId)}
            alt=""
            width={size}
            height={size}
            style={{ borderRadius: '50%', objectFit: 'cover', flexShrink: 0, background: 'rgba(255,255,255,0.08)' }}
            onError={() => setError(true)}
            loading="lazy"
        />
    );
}

function RoleBadge({ roleValue }) {
    if (roleValue === undefined || roleValue === ROLE_NONE) return null;
    const color = getRoleColor(roleValue);
    if (!color) return null;
    return (
        <span style={{
            padding: '0.125rem 0.375rem', borderRadius: '3px',
            fontSize: '0.7rem', fontWeight: '500', whiteSpace: 'nowrap',
            background: color.bg, color: color.text, border: `1px solid ${color.border}`
        }}>
            {getRoleName(roleValue)}
        </span>
    );
}

export function PlayerList({ currentFile, onSelectPlayer, portraitsLoaded: portraitsLoadedProp, onFileError }) {
    const [players, setPlayers] = useState([]);
    const [teams, setTeams] = useState({});
    const [teamList, setTeamList] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [filter, setFilter] = useState('');
    const [selectedTeam, setSelectedTeam] = useState('All');
    const [portraitsAvailable, setPortraitsAvailable] = useState(false);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [playersRes, teamsRes] = await Promise.all([
                    playersApi.getAll(),
                    teamsApi.getAll()
                ]);
                setPlayers(playersRes.data);

                const teamMap = {};
                const sortedTeams = teamsRes.data.sort((a, b) => (a.nickName || a.name).localeCompare(b.nickName || b.name));

                teamsRes.data.forEach(t => {
                    teamMap[t.id] = t.nickName || t.name;
                });
                teamMap[1009] = "Free Agent";

                setTeams(teamMap);
                setTeamList(sortedTeams);

                // Check if portraits are loaded
                try {
                    const status = await portraitApi.getStatus();
                    setPortraitsAvailable(status.loaded);
                } catch { /* portraits not available */ }

            } catch (err) {
                const msg = err.response?.data || err.message || '';
                const isNoFile = typeof msg === 'string' && msg.toLowerCase().includes('no file open');
                if (isNoFile && onFileError) {
                    console.warn('Server has no file open — resetting file state');
                    onFileError();
                } else {
                    setError("Failed to load data");
                    console.error(err);
                }
            } finally {
                setLoading(false);
            }
        };
        fetchData();
    }, []);

    // Re-check portrait status when portraits are loaded after initial mount
    useEffect(() => {
        if (portraitsLoadedProp && !portraitsAvailable) {
            portraitApi.getStatus().then(s => setPortraitsAvailable(s.loaded)).catch(() => {});
        }
    }, [portraitsLoadedProp]);

    const filteredPlayers = players.filter(p => {
        const nameMatch = `${p.firstName} ${p.lastName}`.toLowerCase().includes(filter.toLowerCase());
        const teamMatch = selectedTeam === 'All' || p.teamId === parseInt(selectedTeam);
        return nameMatch && teamMatch;
    }).slice(0, 100);

    if (loading) return <div className="p-4 text-center">Loading Roster...</div>;
    if (error) return <div className="p-4 text-error-color">{error}</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div className="glass-panel" style={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
            <div style={{ padding: '1rem', borderBottom: '1px solid var(--border-color)', display: 'flex', gap: '1rem', alignItems: 'center' }}>
                <input
                    type="text"
                    placeholder="Search Player Name..."
                    value={filter}
                    onChange={(e) => setFilter(e.target.value)}
                    style={{ flex: 1 }}
                />

                <select
                    value={selectedTeam}
                    onChange={(e) => setSelectedTeam(e.target.value)}
                    style={{
                        padding: '0.5rem',
                        background: 'rgba(0,0,0,0.2)',
                        border: '1px solid var(--border-color)',
                        color: 'var(--text-main)',
                        borderRadius: '6px',
                        minWidth: '200px'
                    }}
                >
                    <option value="All">All Teams</option>
                    <option value="1009">Free Agent</option>
                    {teamList.map(t => (
                        <option key={t.id} value={t.id}>{t.nickName || t.name}</option>
                    ))}
                </select>

                <div style={{ alignSelf: 'center', color: 'var(--text-muted)', whiteSpace: 'nowrap' }}>
                    Showing {filteredPlayers.length} matches
                </div>
            </div>

            <div style={{ flex: 1, overflow: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                    <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)', backdropFilter: 'blur(12px)' }}>
                        <tr>
                            {portraitsAvailable && <th style={{ padding: '0.75rem 0.5rem', width: '48px' }}></th>}
                            <th style={{ padding: '1rem' }}>#</th>
                            <th style={{ padding: '1rem' }}>Name</th>
                            <th style={{ padding: '1rem' }}>Position</th>
                            <th style={{ padding: '1rem' }}>Team</th>
                            <th style={{ padding: '1rem' }}>OVR</th>
                            <th style={{ padding: '1rem' }}>Role</th>
                            <th style={{ padding: '1rem' }}>Age</th>
                            <th style={{ padding: '1rem' }}>Action</th>
                        </tr>
                    </thead>
                    <tbody>
                        {filteredPlayers.map(p => (
                            <tr key={p.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                {portraitsAvailable && (
                                    <td style={{ padding: '0.5rem', textAlign: 'center' }}>
                                        <PlayerPortrait portraitId={p.portraitId} size={36} />
                                    </td>
                                )}
                                <td style={{ padding: '0.75rem 1rem' }}>{p.jerseyNumber}</td>
                                <td style={{ padding: '0.75rem 1rem', fontWeight: '500' }}>{p.firstName} {p.lastName}</td>
                                <td style={{ padding: '0.75rem 1rem' }}>{POSITIONS[p.position] || p.position}</td>
                                <td style={{ padding: '0.75rem 1rem' }}>{teams[p.teamId] || p.teamId}</td>
                                <td style={{ padding: '0.75rem 1rem', fontWeight: '600' }}>{p.attributes?.ovr}</td>
                                <td style={{ padding: '0.75rem 1rem' }}>
                                    <RoleBadge roleValue={p.primaryRole} />
                                </td>
                                <td style={{ padding: '0.75rem 1rem' }}>{p.age}</td>
                                <td style={{ padding: '0.75rem 1rem' }}>
                                    <button className="btn btn-secondary" onClick={() => onSelectPlayer(p)}>Edit</button>
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>
        </div>
        )
    );
}
