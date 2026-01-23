import React, { useState, useEffect, useCallback } from 'react';
import { teamsApi, tradesApi } from '../api';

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

export function TradeCenter() {
    const [teams, setTeams] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [fileType, setFileType] = useState('Unknown');

    const [team1, setTeam1] = useState(null);
    const [team2, setTeam2] = useState(null);
    const [playersTeam1, setPlayersTeam1] = useState([]);
    const [playersTeam2, setPlayersTeam2] = useState([]);

    const [showSearchModal, setShowSearchModal] = useState(null);
    const [searchTeamId, setSearchTeamId] = useState(null);
    const [availablePlayers, setAvailablePlayers] = useState([]);
    const [searchFilter, setSearchFilter] = useState('');
    const [searchPosition, setSearchPosition] = useState('');

    const [validationResult, setValidationResult] = useState(null);
    const [executing, setExecuting] = useState(false);

    const [showSavePrompt, setShowSavePrompt] = useState(false);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [teamsResponse, fileTypeResponse] = await Promise.all([
                    teamsApi.getAll(),
                    tradesApi.getFileType()
                ]);
                setTeams(teamsResponse.data);
                setFileType(fileTypeResponse.data.fileType);
            } catch (err) {
                setError("Failed to load data");
                console.error(err);
            } finally {
                setLoading(false);
            }
        };
        fetchData();
    }, []);

    const validateTrade = useCallback(async () => {
        if (!team1 || !team2) return;

        try {
            const request = {
                team1Id: team1.id,
                team2Id: team2.id,
                playerIdsFromTeam1: playersTeam1.map(p => p.id),
                playerIdsFromTeam2: playersTeam2.map(p => p.id)
            };
            const response = await tradesApi.validate(request);
            setValidationResult(response.data);
        } catch (err) {
            console.error("Validation error:", err);
        }
    }, [team1, team2, playersTeam1, playersTeam2]);

    useEffect(() => {
        validateTrade();
    }, [validateTrade]);

    const handleAddPlayer = async (teamId) => {
        setSearchTeamId(teamId);
        setShowSearchModal(teamId);
        setSearchFilter('');
        setSearchPosition('');

        try {
            const roster = await teamsApi.getRoster(teamId);
            const selectedPlayerIds = teamId === team1?.id ? playersTeam1.map(p => p.id) : playersTeam2.map(p => p.id);
            const available = roster.data.filter(p => !selectedPlayerIds.includes(p.id));
            setAvailablePlayers(available);
        } catch (err) {
            console.error("Error fetching roster:", err);
        }
    };

    const handleSelectPlayer = (player) => {
        const playerToAdd = { ...player };
        if (searchTeamId === team1?.id) {
            setPlayersTeam1([...playersTeam1, playerToAdd]);
        } else {
            setPlayersTeam2([...playersTeam2, playerToAdd]);
        }
        setShowSearchModal(null);
    };

    const handleRemovePlayer = (playerId, teamSide) => {
        if (teamSide === 1) {
            setPlayersTeam1(playersTeam1.filter(p => p.id !== playerId));
        } else {
            setPlayersTeam2(playersTeam2.filter(p => p.id !== playerId));
        }
    };

    const handleSwapTeams = () => {
        setTeam1(team2);
        setTeam2(team1);
        setPlayersTeam1(playersTeam2);
        setPlayersTeam2(playersTeam1);
    };

    const handleExecuteTrade = async () => {
        if (!validationResult?.isValid) return;

        try {
            setExecuting(true);
            const request = {
                team1Id: team1.id,
                team2Id: team2.id,
                playerIdsFromTeam1: playersTeam1.map(p => p.id),
                playerIdsFromTeam2: playersTeam2.map(p => p.id)
            };
            await tradesApi.execute(request);
            setShowSavePrompt(true);
            setPlayersTeam1([]);
            setPlayersTeam2([]);
        } catch (err) {
            alert("Error executing trade: " + err.message);
        } finally {
            setExecuting(false);
        }
    };

    const getFilteredPlayers = () => {
        let filtered = availablePlayers;
        if (searchFilter) {
            filtered = filtered.filter(p =>
                `${p.firstName} ${p.lastName}`.toLowerCase().includes(searchFilter.toLowerCase())
            );
        }
        if (searchPosition !== '') {
            filtered = filtered.filter(p => p.position == parseInt(searchPosition));
        }
        return filtered.sort((a, b) => b.attributes.ovr - a.attributes.ovr);
    };

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading teams...</div>;
    if (error) return <div className="glass-panel" style={{ padding: '2rem', color: '#e74c3c' }}>{error}</div>;

    const isRosterFile = fileType === 'Roster';
    const isFranchiseFile = fileType === 'Franchise';

    return (
        <div style={{ height: '100%', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            {isRosterFile && (
                <div className="glass-panel" style={{
                    padding: '1rem',
                    background: 'rgba(231, 76, 60, 0.1)',
                    border: '1px solid #e74c3c',
                    borderRadius: '8px',
                    textAlign: 'center'
                }}>
                    <strong style={{ color: '#e74c3c', fontSize: '0.95rem' }}>
                        ⚠️ Roster File Detected
                    </strong>
                    <p style={{ margin: '0.5rem 0 0 0', color: 'var(--text-muted)', fontSize: '0.85rem' }}>
                        This is a .ROS roster file. Trade execution is limited because roster files typically contain full 53-player teams.
                        <br />
                        Use a .FRA franchise file for full trading capabilities with salary cap management.
                    </p>
                </div>
            )}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '1rem' }}>
                <h2 style={{ margin: 0, fontSize: '1.5rem', fontWeight: 'bold' }}>Trade Center</h2>
                {isFranchiseFile && validationResult && (
                    <div style={{ display: 'flex', alignItems: 'center', gap: '1rem' }}>
                        {validationResult.isValid ? (
                            <span style={{ color: '#27ae60', fontWeight: 'bold' }}>✅ Trade is valid</span>
                        ) : validationResult.issues.some(i => i.includes('cap')) ? (
                            <span style={{ color: '#f39c12', fontWeight: 'bold' }}>⚠️ Warning</span>
                        ) : (
                            <span style={{ color: '#e74c3c', fontWeight: 'bold' }}>❌ Invalid</span>
                        )}
                    </div>
                )}
            </div>

            <div style={{ display: 'flex', gap: '1rem', flex: 1, minHeight: 0 }}>
                <TeamPanel
                    team={team1}
                    teams={teams}
                    selectedTeamId={team1?.id}
                    onTeamSelect={(t) => {
                        setTeam1(t);
                        setPlayersTeam1([]);
                    }}
                    players={playersTeam1}
                    onAddPlayer={() => handleAddPlayer(team1?.id)}
                    onRemovePlayer={(id) => handleRemovePlayer(id, 1)}
                    side={1}
                    disabled={isRosterFile}
                />

                <div style={{ display: 'flex', flexDirection: 'column', justifyContent: 'center', gap: '1rem' }}>
                    <button
                        onClick={handleSwapTeams}
                        className="btn btn-secondary"
                        style={{ writingMode: 'vertical-rl', transform: 'rotate(180deg)', minHeight: '100px' }}
                    >
                        ⇄ Swap Teams
                    </button>
                </div>

                <TeamPanel
                    team={team2}
                    teams={teams}
                    selectedTeamId={team2?.id}
                    onTeamSelect={(t) => {
                        setTeam2(t);
                        setPlayersTeam2([]);
                    }}
                    players={playersTeam2}
                    onAddPlayer={() => handleAddPlayer(team2?.id)}
                    onRemovePlayer={(id) => handleRemovePlayer(id, 2)}
                    side={2}
                    disabled={isRosterFile}
                />
            </div>

            {isFranchiseFile && validationResult && (
                <div className="glass-panel" style={{ padding: '1rem' }}>
                    <h3 style={{ margin: '0 0 1rem 0', fontSize: '1.1rem' }}>Trade Summary</h3>
                    <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: '1rem' }}>
                        <div>
                            <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Roster Changes</div>
                            <div style={{ fontSize: '0.9rem' }}>
                                {team1?.name} {team1?.nickName}: {validationResult.rosterChanges?.team1Current} → {validationResult.rosterChanges?.team1New}
                            </div>
                            <div style={{ fontSize: '0.9rem' }}>
                                {team2?.name} {team2?.nickName}: {validationResult.rosterChanges?.team2Current} → {validationResult.rosterChanges?.team2New}
                            </div>
                        </div>
                        <div>
                            <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Cap Changes</div>
                            <div style={{ fontSize: '0.9rem' }}>
                                {team1?.name} {team1?.nickName}: ${validationResult.capChanges?.team1Current}M → ${validationResult.capChanges?.team1New}M
                            </div>
                            <div style={{ fontSize: '0.9rem' }}>
                                {team2?.name} {team2?.nickName}: ${validationResult.capChanges?.team2Current}M → ${validationResult.capChanges?.team2New}M
                            </div>
                        </div>
                        <div>
                            <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Trade Value</div>
                            <div style={{ fontSize: '0.9rem' }}>
                                {team1?.name} {team1?.nickName}: {validationResult.tradeSummary?.team1PlayerCount} players, OVR {validationResult.tradeSummary?.team1OverallSum}, ${validationResult.tradeSummary?.team1CapHit}M cap hit
                            </div>
                            <div style={{ fontSize: '0.9rem' }}>
                                {team2?.name} {team2?.nickName}: {validationResult.tradeSummary?.team2PlayerCount} players, OVR {validationResult.tradeSummary?.team2OverallSum}, ${validationResult.tradeSummary?.team2CapHit}M cap hit
                            </div>
                        </div>
                    </div>

                    {validationResult.issues.length > 0 && (
                        <div style={{ marginTop: '1rem', color: '#e74c3c' }}>
                            {validationResult.issues.map((issue, idx) => (
                                <div key={idx} style={{ fontSize: '0.9rem' }}>• {issue}</div>
                            ))}
                        </div>
                    )}
                </div>
            )}

            <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                {isRosterFile ? (
                    <div style={{ padding: '1rem', background: 'rgba(243, 156, 18, 0.1)', borderRadius: '8px', textAlign: 'center', color: '#f39c12' }}>
                        💡 Trading is limited in roster files
                    </div>
                ) : (
                    <button
                        onClick={handleExecuteTrade}
                        disabled={!validationResult?.isValid || executing}
                        className="btn"
                        style={{
                            opacity: validationResult?.isValid && !executing ? 1 : 0.5,
                            cursor: validationResult?.isValid && !executing ? 'pointer' : 'not-allowed'
                        }}
                    >
                        {executing ? 'Executing...' : 'Execute Trade'}
                    </button>
                )}
            </div>

            {showSearchModal && (
                <PlayerSearchModal
                    team={teams.find(t => t.id === searchTeamId)}
                    players={getFilteredPlayers()}
                    searchFilter={searchFilter}
                    searchPosition={searchPosition}
                    onSearchFilterChange={setSearchFilter}
                    onSearchPositionChange={setSearchPosition}
                    onSelectPlayer={handleSelectPlayer}
                    onClose={() => setShowSearchModal(null)}
                />
            )}

            {showSavePrompt && (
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
                        textAlign: 'center'
                    }}>
                        <h3 style={{ margin: '0 0 1rem 0', color: '#27ae60' }}>Trade Executed!</h3>
                        <p style={{ color: 'var(--text-muted)', marginBottom: '1.5rem' }}>
                            Remember to save the file to persist the changes.
                        </p>
                        <button
                            onClick={() => setShowSavePrompt(false)}
                            className="btn"
                        >
                            Got it
                        </button>
                    </div>
                </div>
            )}
        </div>
    );
}

function TeamPanel({ team, teams, selectedTeamId, onTeamSelect, players, onAddPlayer, onRemovePlayer, side, disabled }) {
    return (
        <div className="glass-panel" style={{ flex: 1, padding: '1.5rem', display: 'flex', flexDirection: 'column', gap: '1rem', minHeight: 0, opacity: disabled ? 0.6 : 1 }}>
            <div>
                <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.9rem', color: 'var(--text-muted)' }}>Team {side}</label>
                <select
                    value={selectedTeamId || ''}
                    onChange={(e) => onTeamSelect(teams.find(t => t.id == e.target.value))}
                    style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                >
                    <option value="">Select a team...</option>
                    {teams.map(t => (
                        <option key={t.id} value={t.id}>{t.name} {t.nickName}</option>
                    ))}
                </select>
            </div>

            {disabled && team && (
                <div style={{
                    background: 'rgba(243, 156, 18, 0.1)',
                    border: '1px solid #f39c12',
                    padding: '0.75rem',
                    borderRadius: '6px',
                    fontSize: '0.85rem',
                    color: '#f39c12',
                    textAlign: 'center'
                }}>
                    ⚠️ Trading disabled for roster files
                </div>
            )}

            {!disabled && team && (
                <div style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: '0.5rem', minHeight: 0 }}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                        <h3 style={{ margin: 0, fontSize: '1rem' }}>Selected Players ({players.length})</h3>
                        <button
                            onClick={onAddPlayer}
                            className="btn btn-secondary"
                            style={{ fontSize: '0.8rem', padding: '0.4rem 0.8rem' }}
                        >
                            + Add Player
                        </button>
                    </div>

                    <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px' }}>
                        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                            <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)' }}>
                                <tr>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.75rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Name</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.75rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Pos</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.75rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>OVR</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.75rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Age</th>
                                    <th style={{ padding: '0.5rem', width: '80px' }}></th>
                                </tr>
                            </thead>
                            <tbody>
                                {players.map(player => (
                                    <tr key={player.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                        <td style={{ padding: '0.5rem', fontSize: '0.85rem', fontWeight: '500' }}>{player.firstName} {player.lastName}</td>
                                        <td style={{ padding: '0.5rem', fontSize: '0.85rem' }}>{POSITION_NAMES[player.position] || player.position}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.85rem', fontWeight: 'bold', color: player.attributes.ovr >= 90 ? '#27ae60' : player.attributes.ovr >= 80 ? '#f39c12' : player.attributes.ovr >= 70 ? '#e67e22' : '#c0392b' }}>{player.attributes.ovr}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.85rem' }}>{player.age}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'center' }}>
                                            <button
                                                onClick={() => onRemovePlayer(player.id)}
                                                style={{
                                                    background: 'rgba(231, 76, 60, 0.2)',
                                                    color: '#e74c3c',
                                                    border: 'none',
                                                    padding: '0.25rem 0.5rem',
                                                    borderRadius: '4px',
                                                    cursor: 'pointer',
                                                    fontSize: '0.75rem'
                                                }}
                                            >
                                                Remove
                                            </button>
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                        {players.length === 0 && (
                            <div style={{ padding: '2rem', textAlign: 'center', color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                                No players selected
                            </div>
                        )}
                    </div>
                </div>
            )}
        </div>
    );
}

function PlayerSearchModal({ team, players, searchFilter, searchPosition, onSearchFilterChange, onSearchPositionChange, onSelectPlayer, onClose }) {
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
                width: '90%',
                maxWidth: '800px',
                maxHeight: '80vh',
                overflow: 'auto',
                padding: '2rem',
                borderRadius: '12px',
                display: 'flex',
                flexDirection: 'column',
                gap: '1rem'
            }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <h2 style={{ margin: 0, fontSize: '1.5rem' }}>
                        Add Player from {team?.name} {team?.nickName}
                    </h2>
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

                <div style={{ display: 'flex', gap: '1rem' }}>
                    <div style={{ flex: 1 }}>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Search by name</label>
                        <input
                            type="text"
                            placeholder="Player name..."
                            value={searchFilter}
                            onChange={(e) => onSearchFilterChange(e.target.value)}
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        />
                    </div>
                    <div style={{ width: '150px' }}>
                        <label style={{ display: 'block', marginBottom: '0.5rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>Position</label>
                        <select
                            value={searchPosition}
                            onChange={(e) => onSearchPositionChange(e.target.value)}
                            style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        >
                            <option value="">All Positions</option>
                            {POSITION_NAMES.map((pos, idx) => (
                                <option key={idx} value={idx}>{pos}</option>
                            ))}
                        </select>
                    </div>
                </div>

                <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px', minHeight: '300px' }}>
                    <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                        <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)' }}>
                            <tr>
                                <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Name</th>
                                <th style={{ padding: '0.75rem', textAlign: 'left', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Position</th>
                                <th style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>OVR</th>
                                <th style={{ padding: '0.75rem', textAlign: 'right', fontSize: '0.85rem', color: 'var(--text-muted)', borderBottom: '1px solid var(--border-color)' }}>Age</th>
                            </tr>
                        </thead>
                        <tbody>
                            {players.map(player => (
                                <tr
                                    key={player.id}
                                    onClick={() => onSelectPlayer(player)}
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
                                </tr>
                            ))}
                        </tbody>
                    </table>
                    {players.length === 0 && (
                        <div style={{ padding: '2rem', textAlign: 'center', color: 'var(--text-muted)' }}>
                            No players found
                        </div>
                    )}
                </div>
            </div>
        </div>
    );
}
