import React, { useState, useEffect, useCallback } from 'react';
import { playersApi, teamsApi, fileApi } from '../api';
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
    const [dataSource, setDataSource] = useState('auto'); // 'auto' | 'dcht' | 'roster'

    // Drag and drop state - direct on-field dragging
    const [dragState, setDragState] = useState(null); // { position, fromIndex, playerId }
    const [pendingChanges, setPendingChanges] = useState({}); // { position: [playerIds] }
    const [saving, setSaving] = useState(false);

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
                const res = await playersApi.getDepthCharts(selectedTeam, dataSource);
                setDepthChart(res.data);
            } catch (err) {
                setError("Failed to load depth chart");
                console.error(err);
            } finally {
                setLoading(false);
            }
        };
        fetchDepthChart();
    }, [selectedTeam, dataSource]);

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
        playersApi.getDepthCharts(selectedTeam, dataSource).then(res => {
            setDepthChart(res.data);
        });
    };

    // Get effective player order for a position (with pending changes applied)
    const getEffectiveOrder = useCallback((position, originalPlayers) => {
        if (pendingChanges[position]) {
            // Reorder based on pending changes
            const orderMap = new Map(pendingChanges[position].map((id, idx) => [id, idx]));
            return [...originalPlayers].sort((a, b) => {
                const aIdx = orderMap.get(a.player.id) ?? 999;
                const bIdx = orderMap.get(b.player.id) ?? 999;
                return aIdx - bIdx;
            });
        }
        return originalPlayers;
    }, [pendingChanges]);

    // Drag handlers for direct on-field dragging
    const handleDragStart = useCallback((e, position, index, playerId) => {
        e.dataTransfer.effectAllowed = 'move';
        e.dataTransfer.setData('text/plain', JSON.stringify({ position, index, playerId }));
        setDragState({ position, fromIndex: index, playerId });
    }, []);

    const handleDragOver = useCallback((e, position, toIndex) => {
        e.preventDefault();
        if (!dragState || dragState.position !== position) return;
        e.dataTransfer.dropEffect = 'move';
    }, [dragState]);

    const handleDrop = useCallback((e, position, toIndex, players) => {
        e.preventDefault();
        if (!dragState || dragState.position !== position) return;

        const fromIndex = dragState.fromIndex;
        if (fromIndex === toIndex) {
            setDragState(null);
            return;
        }

        // Get current order (either from pending changes or original)
        const currentOrder = pendingChanges[position]
            ? pendingChanges[position]
            : players.map(p => p.player.id);

        // Reorder
        const newOrder = [...currentOrder];
        const [moved] = newOrder.splice(fromIndex, 1);
        newOrder.splice(toIndex, 0, moved);

        setPendingChanges(prev => ({
            ...prev,
            [position]: newOrder
        }));

        setDragState(null);
    }, [dragState, pendingChanges]);

    const handleDragEnd = useCallback(() => {
        setDragState(null);
    }, []);

    // Check if there are any pending changes
    const hasChanges = Object.keys(pendingChanges).length > 0;

    // Save all pending depth chart changes
    const handleSaveAllChanges = useCallback(async () => {
        if (!hasChanges || !selectedTeam) return;

        setSaving(true);
        try {
            // Save each position's changes
            for (const [position, playerOrder] of Object.entries(pendingChanges)) {
                await playersApi.updateDepthChart(selectedTeam, position, playerOrder);
            }

            // Reload depth chart data
            const res = await playersApi.getDepthCharts(selectedTeam, dataSource);
            setDepthChart(res.data);
            setPendingChanges({});
        } catch (err) {
            setError(`Failed to save depth chart: ${err.message}`);
        } finally {
            setSaving(false);
        }
    }, [hasChanges, selectedTeam, pendingChanges, dataSource]);

    // Discard pending changes
    const handleDiscardChanges = useCallback(() => {
        setPendingChanges({});
    }, []);

    // Save file after depth chart changes
    const handleSaveFile = useCallback(async () => {
        try {
            await fileApi.save();
            alert('Changes saved to file!');
        } catch (err) {
            alert(`Error saving file: ${err.message}`);
        }
    }, []);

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
                    onChange={(e) => {
                        if (hasChanges) {
                            if (!confirm('You have unsaved changes. Discard them?')) return;
                            setPendingChanges({});
                        }
                        setSelectedTeam(e.target.value);
                    }}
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

                {/* Data Source Toggle */}
                <div style={{ display: 'flex', gap: '0.5rem', background: 'rgba(0,0,0,0.2)', borderRadius: '6px', padding: '0.25rem', alignItems: 'center' }}>
                    <span style={{ padding: '0 0.5rem', fontSize: '0.8rem', color: 'var(--text-dim)' }}>Source:</span>
                    <button
                        className={`btn ${dataSource === 'auto' ? '' : 'btn-secondary'}`}
                        onClick={() => {
                            if (hasChanges && !confirm('You have unsaved changes. Discard them?')) return;
                            setPendingChanges({});
                            setDataSource('auto');
                        }}
                        style={{ padding: '0.5rem 0.75rem', fontSize: '0.85rem' }}
                        title="Use DCHT table if available, otherwise fall back to roster"
                    >
                        Auto
                    </button>
                    <button
                        className={`btn ${dataSource === 'dcht' ? '' : 'btn-secondary'}`}
                        onClick={() => {
                            if (hasChanges && !confirm('You have unsaved changes. Discard them?')) return;
                            setPendingChanges({});
                            setDataSource('dcht');
                        }}
                        style={{ padding: '0.5rem 0.75rem', fontSize: '0.85rem' }}
                        title="Use depth chart table (DCHT) data"
                        disabled={!depthChart?.hasDchtData}
                    >
                        Depth Chart
                    </button>
                    <button
                        className={`btn ${dataSource === 'roster' ? '' : 'btn-secondary'}`}
                        onClick={() => {
                            if (hasChanges && !confirm('You have unsaved changes. Discard them?')) return;
                            setPendingChanges({});
                            setDataSource('roster');
                        }}
                        style={{ padding: '0.5rem 0.75rem', fontSize: '0.85rem' }}
                        title="Show all players from roster sorted by OVR"
                    >
                        Full Roster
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

                <button
                    className="btn btn-secondary"
                    onClick={handleSaveFile}
                    style={{ padding: '0.5rem 1rem' }}
                    title="Save all changes to disk"
                >
                    💾 Save to Disk
                </button>
            </div>

            {depthChart?.source === 'dcht' && (
                <div style={{
                    background: 'rgba(34, 197, 94, 0.1)',
                    border: '1px solid rgba(34, 197, 94, 0.3)',
                    borderRadius: '6px',
                    padding: '0.5rem 0.75rem',
                    marginBottom: '1rem',
                    fontSize: '0.8rem',
                    color: '#22c55e',
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem'
                }}>
                    <span>💡</span>
                    <span>Using DCHT table. Drag players to reorder depth chart. Click to view/edit player details.</span>
                </div>
            )}
            {depthChart?.source === 'roster' && depthChart?.hasDchtData && (
                <div style={{
                    background: 'rgba(59, 130, 246, 0.1)',
                    border: '1px solid rgba(59, 130, 246, 0.3)',
                    borderRadius: '6px',
                    padding: '0.5rem 0.75rem',
                    marginBottom: '1rem',
                    fontSize: '0.8rem',
                    color: '#3b82f6',
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem'
                }}>
                    <span>📋</span>
                    <span>Showing full roster sorted by OVR. Drag-and-drop disabled. Switch to "Depth Chart" or "Auto" to edit positions.</span>
                </div>
            )}
            {depthChart?.source === 'roster' && !depthChart?.hasDchtData && (
                <div style={{
                    background: 'rgba(234, 179, 8, 0.1)',
                    border: '1px solid rgba(234, 179, 8, 0.3)',
                    borderRadius: '6px',
                    padding: '0.5rem 0.75rem',
                    marginBottom: '1rem',
                    fontSize: '0.8rem',
                    color: '#eab308'
                }}>
                    This file does not have depth chart data (DCHT table). Players are sorted by OVR.
                </div>
            )}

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
                    const originalPlayers = depthChart?.positions[position] || [];
                    const effectivePlayers = getEffectiveOrder(position, originalPlayers);
                    const filteredPlayers = filterPlayers(effectivePlayers);
                    const hasPendingChange = !!pendingChanges[position];
                    // Can only drag when using DCHT source and there are multiple players
                    const canDrag = depthChart?.source === 'dcht' && filteredPlayers.length > 1;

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
                                zIndex: dragState?.position === position ? 100 : 10
                            }}
                        >
                            <div style={{
                                background: hasPendingChange ? 'rgba(234, 179, 8, 0.9)' : 'rgba(0,0,0,0.8)',
                                color: 'white',
                                padding: '0.25rem 0.5rem',
                                borderRadius: '4px',
                                fontSize: '0.75rem',
                                fontWeight: 'bold',
                                marginBottom: '0.25rem',
                                whiteSpace: 'nowrap'
                            }}>
                                {position}
                                {hasPendingChange && ' *'}
                            </div>

                            <div style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem' }}>
                                {filteredPlayers.slice(0, 3).map((item, index) => {
                                    const isDragging = dragState?.playerId === item.player.id;
                                    const isDropTarget = dragState && dragState.position === position && dragState.fromIndex !== index;

                                    return (
                                        <div
                                            key={item.player.id}
                                            draggable={canDrag}
                                            onDragStart={(e) => canDrag && handleDragStart(e, position, index, item.player.id)}
                                            onDragOver={(e) => canDrag && handleDragOver(e, position, index)}
                                            onDrop={(e) => canDrag && handleDrop(e, position, index, effectivePlayers)}
                                            onDragEnd={handleDragEnd}
                                            onClick={() => handlePlayerClick(item.player)}
                                            onMouseEnter={() => !dragState && setHoveredPlayer(item.player)}
                                            onMouseLeave={() => setHoveredPlayer(null)}
                                            style={{
                                                background: isDragging
                                                    ? 'rgba(59, 130, 246, 0.8)'
                                                    : 'rgba(0,0,0,0.9)',
                                                color: 'white',
                                                padding: '0.5rem',
                                                borderRadius: '6px',
                                                fontSize: '0.8rem',
                                                minWidth: '120px',
                                                cursor: canDrag ? 'grab' : 'pointer',
                                                transition: 'transform 0.2s, box-shadow 0.2s, border-color 0.2s',
                                                border: isDropTarget
                                                    ? '2px dashed #3b82f6'
                                                    : '1px solid rgba(255,255,255,0.15)',
                                                opacity: isDragging ? 0.5 : 1,
                                                userSelect: 'none',
                                                position: 'relative'
                                            }}
                                            onMouseOver={(e) => {
                                                if (!dragState) {
                                                    e.currentTarget.style.transform = 'scale(1.05)';
                                                    e.currentTarget.style.boxShadow = '0 4px 12px rgba(0,0,0,0.3)';
                                                }
                                            }}
                                            onMouseOut={(e) => {
                                                e.currentTarget.style.transform = 'scale(1)';
                                                e.currentTarget.style.boxShadow = 'none';
                                            }}
                                        >
                                            {/* Depth indicator badge */}
                                            <div style={{
                                                position: 'absolute',
                                                top: '-6px',
                                                left: '-6px',
                                                width: '18px',
                                                height: '18px',
                                                borderRadius: '50%',
                                                background: index === 0 ? '#22c55e' : 'rgba(100,100,100,0.8)',
                                                display: 'flex',
                                                alignItems: 'center',
                                                justifyContent: 'center',
                                                fontSize: '0.6rem',
                                                fontWeight: 'bold',
                                                color: index === 0 ? 'black' : 'white',
                                                border: '1px solid rgba(255,255,255,0.2)'
                                            }}>
                                                {index + 1}
                                            </div>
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
                                        </div>
                                    );
                                })}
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

            {/* Floating Save Bar - appears when there are pending changes */}
            {hasChanges && (
                <div style={{
                    position: 'fixed',
                    bottom: '2rem',
                    left: '50%',
                    transform: 'translateX(-50%)',
                    background: 'rgba(0,0,0,0.95)',
                    border: '2px solid #eab308',
                    borderRadius: '12px',
                    padding: '1rem 1.5rem',
                    zIndex: 1000,
                    display: 'flex',
                    alignItems: 'center',
                    gap: '1rem',
                    boxShadow: '0 8px 32px rgba(0,0,0,0.5)'
                }}>
                    <span style={{ color: '#eab308', fontWeight: 'bold' }}>
                        {Object.keys(pendingChanges).length} position{Object.keys(pendingChanges).length > 1 ? 's' : ''} modified
                    </span>
                    <button
                        onClick={handleDiscardChanges}
                        className="btn btn-secondary"
                        style={{ padding: '0.5rem 1rem' }}
                        disabled={saving}
                    >
                        Discard
                    </button>
                    <button
                        onClick={handleSaveAllChanges}
                        className="btn"
                        style={{
                            padding: '0.5rem 1rem',
                            background: '#22c55e'
                        }}
                        disabled={saving}
                    >
                        {saving ? 'Saving...' : 'Save Changes'}
                    </button>
                </div>
            )}
        </div>
        )
    );
}