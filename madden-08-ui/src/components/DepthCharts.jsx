import React, { useState, useEffect } from 'react';
import { playersApi, teamsApi } from '../api';
import { PlayerEditor } from './PlayerEditor';
import { FileRequiredPrompt } from './FileRequiredPrompt';

const POSITION_NAMES = ['QB', 'HB', 'FB', 'WR', 'TE', 'LT', 'LG', 'C', 'RG', 'RT', 'LE', 'RE', 'DT', 'LOLB', 'MLB', 'ROLB', 'CB', 'FS', 'SS', 'K', 'P'];

const OFFENSIVE_POSITIONS = ['QB', 'HB', 'FB', 'WR', 'TE', 'LT', 'LG', 'C', 'RG', 'RT'];

const DEFENSIVE_POSITIONS = ['LE', 'RE', 'DT', 'LOLB', 'MLB', 'ROLB', 'CB', 'FS', 'SS'];

const SPECIAL_TEAMS_POSITIONS = ['K', 'P'];

const getOvrColor = (ovr) => {
    if (ovr >= 90) return '#22c55e';
    if (ovr >= 80) return '#3b82f6';
    if (ovr >= 70) return '#eab308';
    return '#ef4444';
};

const OFFENSIVE_FIELD_POSITIONS = {
    WR: { left: '8%', top: '15%' },
    LT: { left: '23%', top: '15%' },
    LG: { left: '36%', top: '15%' },
    C: { left: '50%', top: '15%' },
    RG: { left: '64%', top: '15%' },
    RT: { left: '77%', top: '15%' },
    TE: { left: '92%', top: '15%' },

    QB: { left: '50%', top: '55%' },
    FB: { left: '35%', top: '75%' },
    HB: { left: '65%', top: '75%' }
};

const DEFENSIVE_FIELD_POSITIONS = {
    LE: { left: '20%', top: '15%' },
    DT: { left: '50%', top: '15%' },
    RE: { left: '80%', top: '15%' },

    LOLB: { left: '20%', top: '50%' },
    MLB: { left: '50%', top: '50%' },
    ROLB: { left: '80%', top: '50%' },

    CB: { left: '10%', top: '80%' },
    SS: { left: '40%', top: '80%' },
    FS: { left: '60%', top: '80%' }
};

const SPECIAL_TEAMS_FIELD_POSITIONS = {
    K: { left: '40%', top: '50%' },
    P: { left: '60%', top: '50%' }
};

export function DepthCharts({ currentFile }) {
    const [teams, setTeams] = useState([]);
    const [selectedTeam, setSelectedTeam] = useState('');
    const [depthChart, setDepthChart] = useState(null);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [formation, setFormation] = useState('offense');
    const [filter, setFilter] = useState('');
    const [selectedPlayer, setSelectedPlayer] = useState(null);
    const [hoveredPlayer, setHoveredPlayer] = useState(null);

    useEffect(() => {
        const fetchTeams = async () => {
            try {
                setLoading(true);
                const teamsRes = await teamsApi.getAll();
                const sortedTeams = teamsRes.data.sort((a, b) => (a.nickName || a.name).localeCompare(b.nickName || b.name));
                setTeams(sortedTeams);
                if (sortedTeams.length > 0) {
                    setSelectedTeam(sortedTeams[0].id.toString());
                }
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
        const fetchDepthChart = async () => {
            if (!selectedTeam) return;
            try {
                setLoading(true);
                const res = await playersApi.getDepthCharts(selectedTeam);
                setDepthChart(res.data);
            } catch (err) {
                setError("Failed to load depth chart");
                console.error(err);
            } finally {
                setLoading(false);
            }
        };
        fetchDepthChart();
    }, [selectedTeam]);

    const getFieldPositions = () => {
        switch (formation) {
            case 'offense':
                return OFFENSIVE_FIELD_POSITIONS;
            case 'defense':
                return DEFENSIVE_FIELD_POSITIONS;
            case 'special':
                return SPECIAL_TEAMS_FIELD_POSITIONS;
            default:
                return {};
        }
    };

    const filterPlayers = (players) => {
        if (!filter) return players;
        return players.filter(p =>
            `${p.player.firstName} ${p.player.lastName}`.toLowerCase().includes(filter.toLowerCase())
        );
    };

    const handlePlayerClick = (player) => {
        setSelectedPlayer(player);
    };

    const handlePlayerUpdate = () => {
        playersApi.getDepthCharts(selectedTeam).then(res => {
            setDepthChart(res.data);
        });
    };

    if (loading && !depthChart) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading Depth Charts...</div>;
    if (error) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center', color: 'var(--text-error)' }}>{error}</div>;

    const fieldPositions = getFieldPositions();
    const positions = Object.keys(fieldPositions);

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div className="glass-panel" style={{ height: '100%', display: 'flex', flexDirection: 'column', padding: '1rem' }}>
            <div style={{ display: 'flex', gap: '1rem', marginBottom: '1rem', flexWrap: 'wrap', alignItems: 'center' }}>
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
                    {teams.map(t => (
                        <option key={t.id} value={t.id}>{t.nickName || t.name}</option>
                    ))}
                </select>

                <div style={{ display: 'flex', gap: '0.5rem', background: 'rgba(0,0,0,0.2)', borderRadius: '6px', padding: '0.25rem' }}>
                    <button
                        className={`btn ${formation === 'offense' ? '' : 'btn-secondary'}`}
                        onClick={() => setFormation('offense')}
                        style={{ padding: '0.5rem 1rem' }}
                    >
                        Offense
                    </button>
                    <button
                        className={`btn ${formation === 'defense' ? '' : 'btn-secondary'}`}
                        onClick={() => setFormation('defense')}
                        style={{ padding: '0.5rem 1rem' }}
                    >
                        Defense
                    </button>
                    <button
                        className={`btn ${formation === 'special' ? '' : 'btn-secondary'}`}
                        onClick={() => setFormation('special')}
                        style={{ padding: '0.5rem 1rem' }}
                    >
                        Special Teams
                    </button>
                </div>

                <input
                    type="text"
                    placeholder="Search players..."
                    value={filter}
                    onChange={(e) => setFilter(e.target.value)}
                    style={{
                        padding: '0.5rem',
                        background: 'rgba(0,0,0,0.2)',
                        border: '1px solid var(--border-color)',
                        color: 'var(--text-main)',
                        borderRadius: '6px',
                        flex: 1,
                        minWidth: '200px'
                    }}
                />
            </div>

            <div style={{
                flex: 1,
                position: 'relative',
                background: 'linear-gradient(to bottom, #2d5a27 0%, #3d7a37 50%, #2d5a27 100%)',
                borderRadius: '8px',
                overflow: 'hidden',
                minHeight: '500px'
            }}>
                <div style={{
                    position: 'absolute',
                    top: '50%',
                    left: 0,
                    right: 0,
                    height: '2px',
                    background: 'rgba(255,255,255,0.3)'
                }} />

                {positions.map(position => {
                    const posData = fieldPositions[position];
                    const positionPlayers = depthChart?.positions[position] || [];
                    const filteredPlayers = filterPlayers(positionPlayers);

                    if (filteredPlayers.length === 0) return null;

                    return (
                        <div
                            key={position}
                            style={{
                                position: 'absolute',
                                left: posData.left,
                                top: posData.top,
                                transform: 'translate(-50%, -50%)',
                                display: 'flex',
                                flexDirection: 'column',
                                alignItems: 'center',
                                zIndex: 10
                            }}
                        >
                            <div style={{
                                background: 'rgba(0,0,0,0.8)',
                                color: 'white',
                                padding: '0.25rem 0.5rem',
                                borderRadius: '4px',
                                fontSize: '0.75rem',
                                fontWeight: 'bold',
                                marginBottom: '0.25rem',
                                whiteSpace: 'nowrap'
                            }}>
                                {position}
                            </div>

                            <div style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem' }}>
                                {filteredPlayers.slice(0, 3).map((item, index) => (
                                    <div
                                        key={item.player.id}
                                        onClick={() => handlePlayerClick(item.player)}
                                        onMouseEnter={() => setHoveredPlayer(item.player)}
                                        onMouseLeave={() => setHoveredPlayer(null)}
                                        style={{
                                            background: 'rgba(0,0,0,0.9)',
                                            color: 'white',
                                            padding: '0.5rem',
                                            borderRadius: '6px',
                                            fontSize: '0.8rem',
                                            minWidth: '120px',
                                            cursor: 'pointer',
                                            transition: 'transform 0.2s, box-shadow 0.2s',
                                            border: index === 0 ? '2px solid #22c55e' : '1px solid rgba(255,255,255,0.1)'
                                        }}
                                        onMouseOver={(e) => {
                                            e.currentTarget.style.transform = 'scale(1.05)';
                                            e.currentTarget.style.boxShadow = '0 4px 12px rgba(0,0,0,0.3)';
                                        }}
                                        onMouseOut={(e) => {
                                            e.currentTarget.style.transform = 'scale(1)';
                                            e.currentTarget.style.boxShadow = 'none';
                                        }}
                                    >
                                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.25rem' }}>
                                            <span style={{ fontWeight: 'bold' }}>{item.player.firstName.charAt(0)}. {item.player.lastName}</span>
                                            <span style={{
                                                fontSize: '1rem',
                                                fontWeight: 'bold',
                                                color: getOvrColor(item.player.attributes.ovr)
                                            }}>
                                                {item.player.attributes.ovr}
                                            </span>
                                        </div>
                                        <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.7rem', color: 'rgba(255,255,255,0.7)' }}>
                                            <span>#{item.player.jerseyNumber}</span>
                                            <span>{item.player.age}yo</span>
                                        </div>
                                        <div style={{ fontSize: '0.65rem', color: 'rgba(255,255,255,0.5)', marginTop: '0.25rem' }}>
                                            {item.depthLabel}
                                        </div>
                                    </div>
                                ))}
                            </div>
                        </div>
                    );
                })}
            </div>

            {hoveredPlayer && (
                <div style={{
                    position: 'fixed',
                    bottom: '2rem',
                    right: '2rem',
                    background: 'rgba(0,0,0,0.9)',
                    color: 'white',
                    padding: '1rem',
                    borderRadius: '8px',
                    minWidth: '250px',
                    zIndex: 1000,
                    border: '1px solid var(--border-color)'
                }}>
                    <div style={{ fontSize: '1.1rem', fontWeight: 'bold', marginBottom: '0.5rem' }}>
                        {hoveredPlayer.firstName} {hoveredPlayer.lastName}
                    </div>
                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem', fontSize: '0.9rem' }}>
                        <div>Position: {POSITION_NAMES[hoveredPlayer.position] || hoveredPlayer.position}</div>
                        <div>Jersey: #{hoveredPlayer.jerseyNumber}</div>
                        <div>Age: {hoveredPlayer.age}</div>
                        <div>Height: {hoveredPlayer.heightDisplay}</div>
                        <div>Weight: {hoveredPlayer.weight} lbs</div>
                        <div>Years Pro: {hoveredPlayer.yearsPro}</div>
                    </div>
                    <div style={{ marginTop: '0.5rem', paddingTop: '0.5rem', borderTop: '1px solid rgba(255,255,255,0.1)' }}>
                        <div style={{ fontSize: '0.8rem', color: 'rgba(255,255,255,0.7)' }}>Contract</div>
                        <div style={{ fontSize: '0.9rem' }}>
                            ${hoveredPlayer.contract.totalSalary / 1000000}M / {hoveredPlayer.contract.length} yrs
                        </div>
                    </div>
                </div>
            )}

            {selectedPlayer && (
                <PlayerEditor
                    player={selectedPlayer}
                    onClose={() => setSelectedPlayer(null)}
                    onUpdate={handlePlayerUpdate}
                />
            )}
        </div>
        )
    );
}