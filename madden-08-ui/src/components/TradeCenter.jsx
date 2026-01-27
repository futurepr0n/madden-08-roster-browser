import React, { useState, useEffect, useCallback } from 'react';
import { teamsApi, tradesApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';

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

export function TradeCenter({ currentFile }) {
    const [teams, setTeams] = useState([]);
    const [fantasyTeams, setFantasyTeams] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [fileType, setFileType] = useState('Unknown');

    const [mode, setMode] = useState('trade');
    const [commissionerMode, setCommissionerMode] = useState(false);

    const [team1, setTeam1] = useState(null);
    const [team2, setTeam2] = useState(null);
    const [playersTeam1, setPlayersTeam1] = useState([]);
    const [playersTeam2, setPlayersTeam2] = useState([]);

    const [fantasyTeam, setFantasyTeam] = useState(null);
    const [isDrafting, setIsDrafting] = useState(false);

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
                const [teamsResponse, fileTypeResponse, fantasyTeamsResponse] = await Promise.all([
                    teamsApi.getAll(),
                    tradesApi.getFileType(),
                    teamsApi.getFantasyTeams()
                ]);
                setTeams(teamsResponse.data);
                setFileType(fileTypeResponse.data.fileType);
                setFantasyTeams(fantasyTeamsResponse.data);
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
                playerIdsFromTeam2: playersTeam2.map(p => p.id),
                force: commissionerMode
            };
            const response = await tradesApi.validate(request);
            setValidationResult(response.data);
        } catch (err) {
            console.error("Validation error:", err);
        }
    }, [team1, team2, playersTeam1, playersTeam2, commissionerMode]);

    useEffect(() => {
        if (mode === 'trade') {
            validateTrade();
        }
    }, [validateTrade, mode]);

    const handleAddPlayer = async (teamId) => {
        setSearchTeamId(teamId);
        setShowSearchModal(teamId);
        setSearchFilter('');
        setSearchPosition('');

        try {
            const roster = await teamsApi.getRoster(teamId);
            const selectedPlayerIds = (mode === 'trade' && teamId === team1?.id) ? playersTeam1.map(p => p.id) :
                (mode === 'trade' && teamId === team2?.id) ? playersTeam2.map(p => p.id) :
                    [];
            const available = roster.data.filter(p => !selectedPlayerIds.includes(p.id));
            setAvailablePlayers(available);
        } catch (err) {
            console.error("Error fetching roster:", err);
        }
    };

    const handleSelectPlayer = (player) => {
        if (mode === 'trade') {
            const playerToAdd = { ...player };
            if (searchTeamId === team1?.id) {
                setPlayersTeam1([...playersTeam1, playerToAdd]);
            } else {
                setPlayersTeam2([...playersTeam2, playerToAdd]);
            }
            setShowSearchModal(null);
        } else if (mode === 'fantasy') {
            // Instant Draft
            handleDraftPlayer(player);
        }
    };

    const handleDraftPlayer = async (player, specificTargetTeamId = null, swapPlayerId = null) => {
        const targetTeamId = specificTargetTeamId || fantasyTeam?.id;
        if (!targetTeamId) return;

        try {
            setIsDrafting(true);
            // Drafting is effectively a forced trade from source team to fantasy team (or FA)
            // If swapPlayerId is provided, we send that player back.
            const request = {
                team1Id: player.teamId,
                team2Id: targetTeamId,
                playerIdsFromTeam1: [player.id],
                playerIdsFromTeam2: swapPlayerId ? [swapPlayerId] : [], // Send swap player if provided
                force: true // Always forced in fantasy draft
            };

            await tradesApi.execute(request);
            // Close modal, show success? Or keep modal open for fast drafting?
            // Let's keep modal open but remove player from list
            setAvailablePlayers(prev => prev.filter(p => p.id !== player.id));
            setShowSearchModal(null); // Close for now to refresh main UI maybe? Or just show a toast?
            // Actually, let's just close it and let user re-open or implement a better flow later
            setShowSavePrompt(true);
        } catch (err) {
            alert("Error drafting player: " + err.message);
        } finally {
            setIsDrafting(false);
        }
    }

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
        if (!validationResult?.isValid && !commissionerMode) return;

        try {
            setExecuting(true);
            const request = {
                team1Id: team1.id,
                team2Id: team2.id,
                playerIdsFromTeam1: playersTeam1.map(p => p.id),
                playerIdsFromTeam2: playersTeam2.map(p => p.id),
                force: commissionerMode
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

    // Fantasy Player Search - needs to search ALL teams
    const handleOpenFantasySearch = async () => {
        setShowSearchModal('FANTASY_POOL');
        setAvailablePlayers([]); // Clear first
        // In a real app we might want a dedicated search endpoint, but for now let's just
        // show a "Select Team to scout" in the modal or pre-load a team?
        // Let's actually change the modal for Fantasy mode to require picking a source team first
    }

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading teams...</div>;
    if (error) return <div className="glass-panel" style={{ padding: '2rem', color: '#e74c3c' }}>{error}</div>;

    const isRosterFile = fileType === 'Roster';
    const isFranchiseFile = fileType === 'Franchise';

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div style={{ height: '100%', display: 'flex', flexDirection: 'column', gap: '1rem' }}>

            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
                <div style={{ display: 'flex', gap: '0.5rem' }}>
                    <button
                        className={`btn ${mode === 'trade' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setMode('trade')}
                    >
                        Standard Trade
                    </button>
                    <button
                        className={`btn ${mode === 'fantasy' ? 'btn-primary' : 'btn-secondary'}`}
                        onClick={() => setMode('fantasy')}
                    >
                        Fantasy Draft
                    </button>
                </div>

                <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                    <label style={{ fontSize: '0.9rem', color: 'var(--text-muted)', cursor: 'pointer', display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                        <input
                            type="checkbox"
                            checked={commissionerMode}
                            onChange={(e) => setCommissionerMode(e.target.checked)}
                            style={{ accentColor: '#e74c3c', width: '16px', height: '16px' }}
                        />
                        <span style={{ color: commissionerMode ? '#e74c3c' : 'var(--text-muted)', fontWeight: commissionerMode ? 'bold' : 'normal' }}>
                            Commissioner Mode
                        </span>
                    </label>
                </div>
            </div>

            {commissionerMode && (
                <div className="glass-panel" style={{
                    padding: '0.75rem',
                    background: 'rgba(231, 76, 60, 0.1)',
                    border: '1px solid #e74c3c',
                    borderRadius: '8px',
                    textAlign: 'center',
                    fontSize: '0.85rem',
                    color: '#e74c3c'
                }}>
                    <strong>⚠️ Commissioner Mode Active:</strong> Trade rules (Salary Cap, Roster Limits, File Type) will be bypassed.
                </div>
            )}

            {isRosterFile && !commissionerMode && mode === 'trade' && (
                <div className="glass-panel" style={{
                    padding: '0.75rem',
                    background: 'rgba(243, 156, 18, 0.1)',
                    border: '1px solid #f39c12',
                    borderRadius: '8px',
                    textAlign: 'center'
                }}>
                    <strong style={{ color: '#f39c12', fontSize: '0.9rem' }}>Limited Functionality</strong>
                    <p style={{ margin: '0.2rem 0 0 0', color: 'var(--text-muted)', fontSize: '0.8rem' }}>
                        Trading is restricted in .ROS files. Enable Commissioner Mode to override.
                    </p>
                </div>
            )}

            {mode === 'fantasy' ? (
                <FantasyDraftPanel
                    fantasyTeams={fantasyTeams}
                    selectedTeam={fantasyTeam}
                    onSelectTeam={setFantasyTeam}
                    allTeams={teams}
                    onDraftPlayer={handleDraftPlayer}
                    isDrafting={isDrafting}
                />
            ) : (
                <>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '1rem' }}>
                        <h2 style={{ margin: 0, fontSize: '1.5rem', fontWeight: 'bold' }}>Trade Center</h2>

                        {validationResult && (
                            <div style={{ display: 'flex', alignItems: 'center', gap: '1rem' }}>
                                {validationResult.isValid ? (
                                    <span style={{ color: '#27ae60', fontWeight: 'bold' }}>✅ Valid</span>
                                ) : commissionerMode ? (
                                    <span style={{ color: '#f39c12', fontWeight: 'bold' }}>⚠️ Invalid (Override Active)</span>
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
                            disabled={false}
                        />

                        <div style={{ display: 'flex', flexDirection: 'column', justifyContent: 'center', gap: '1rem' }}>
                            <button
                                onClick={handleSwapTeams}
                                className="btn btn-secondary"
                                style={{ writingMode: 'vertical-rl', transform: 'rotate(180deg)', minHeight: '100px' }}
                            >
                                ⇄ Swap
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
                            disabled={false}
                        />
                    </div>

                    {validationResult && (
                        <div className="glass-panel" style={{ padding: '1rem' }}>
                            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: '1rem' }}>
                                <div>
                                    <div style={{ color: 'var(--text-muted)', fontSize: '0.8rem' }}>Roster Changes</div>
                                    <div style={{ fontSize: '0.85rem' }}>
                                        {team1?.nickName}: {validationResult.rosterChanges?.team1Current} → {validationResult.rosterChanges?.team1New}
                                    </div>
                                    <div style={{ fontSize: '0.85rem' }}>
                                        {team2?.nickName}: {validationResult.rosterChanges?.team2Current} → {validationResult.rosterChanges?.team2New}
                                    </div>
                                </div>
                                <div>
                                    <div style={{ color: 'var(--text-muted)', fontSize: '0.8rem' }}>Cap Impact</div>
                                    <div style={{ fontSize: '0.85rem' }}>
                                        {team1?.nickName}: ${validationResult.capChanges?.team1Current}M → ${validationResult.capChanges?.team1New}M
                                    </div>
                                    <div style={{ fontSize: '0.85rem' }}>
                                        {team2?.nickName}: ${validationResult.capChanges?.team2Current}M → ${validationResult.capChanges?.team2New}M
                                    </div>
                                </div>
                            </div>
                            {validationResult.issues.length > 0 && (
                                <div style={{ marginTop: '0.5rem', color: '#e74c3c' }}>
                                    {validationResult.issues.map((issue, idx) => (
                                        <div key={idx} style={{ fontSize: '0.85rem' }}>• {issue}</div>
                                    ))}
                                </div>
                            )}
                        </div>
                    )}

                    <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                        <button
                            onClick={handleExecuteTrade}
                            disabled={(!validationResult?.isValid && !commissionerMode) || executing}
                            className="btn"
                            style={{
                                opacity: (validationResult?.isValid || commissionerMode) && !executing ? 1 : 0.5,
                                cursor: (validationResult?.isValid || commissionerMode) && !executing ? 'pointer' : 'not-allowed',
                                background: commissionerMode && !validationResult?.isValid ? '#e67e22' : undefined // Orange warning color for forced trades
                            }}
                        >
                            {executing ? 'Executing...' : commissionerMode && !validationResult?.isValid ? 'Force Execute Trade' : 'Execute Trade'}
                        </button>
                    </div>
                </>
            )}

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
                    mode={mode}
                />
            )}

            {showSavePrompt && (
                <div style={{
                    position: 'fixed', top: 0, left: 0, right: 0, bottom: 0,
                    background: 'rgba(0,0,0,0.8)', display: 'flex', justifyContent: 'center', alignItems: 'center', zIndex: 1000
                }}>
                    <div className="glass-panel" style={{ width: '400px', padding: '2rem', borderRadius: '12px', textAlign: 'center' }}>
                        <h3 style={{ margin: '0 0 1rem 0', color: '#27ae60' }}>Success!</h3>
                        <p style={{ color: 'var(--text-muted)', marginBottom: '1.5rem' }}>
                            Changes applied. Remember to save the file.
                        </p>
                        <button onClick={() => setShowSavePrompt(false)} className="btn">Got it</button>
                    </div>
                </div>
            )}
        </div>
        )
    );
}

// New component for handling Trade/Swap options
function TradeOptionModal({ targetPlayer, myRoster, onConfirm, onCancel, isFA }) {
    const [tradeType, setTradeType] = useState('acquire'); // 'acquire' or 'swap'
    const [playerToSwap, setPlayerToSwap] = useState("");

    // Swap Filtering State
    const [swapFilterPosition, setSwapFilterPosition] = useState("");
    const [filterSamePosition, setFilterSamePosition] = useState(false);

    // Filter myRoster based on swap filters
    const filteredRoster = myRoster.filter(p => {
        // If sorting matching position
        if (filterSamePosition) {
            return p.position === targetPlayer.position;
        }
        // If manual filter
        if (swapFilterPosition !== "") {
            return p.position === parseInt(swapFilterPosition);
        }
        return true;
    }).sort((a, b) => b.attributes.ovr - a.attributes.ovr);


    if (isFA) {
        // Simple confirmation for FA
        return (
            <div style={{
                position: 'fixed', top: 0, left: 0, right: 0, bottom: 0,
                background: 'rgba(0,0,0,0.8)', display: 'flex', justifyContent: 'center', alignItems: 'center', zIndex: 1100
            }}>
                <div className="glass-panel" style={{ width: '400px', padding: '1.5rem', borderRadius: '12px' }}>
                    <h3 style={{ margin: '0 0 1rem 0' }}>Draft Free Agent</h3>
                    <p style={{ fontSize: '0.9rem' }}>Sign <strong>{targetPlayer.firstName} {targetPlayer.lastName}</strong> to your roster?</p>
                    <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end', marginTop: '1.5rem' }}>
                        <button onClick={onCancel} className="btn btn-secondary">Cancel</button>
                        <button onClick={() => onConfirm({ type: 'acquire' })} className="btn btn-primary">Sign Player</button>
                    </div>
                </div>
            </div>
        );
    }

    return (
        <div style={{
            position: 'fixed', top: 0, left: 0, right: 0, bottom: 0,
            background: 'rgba(0,0,0,0.8)', display: 'flex', justifyContent: 'center', alignItems: 'center', zIndex: 1100
        }}>
            <div className="glass-panel" style={{ width: '500px', padding: '1.5rem', borderRadius: '12px', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
                <h3 style={{ margin: 0 }}>Trade for {targetPlayer.firstName} {targetPlayer.lastName}</h3>

                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }}>
                    <label style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', cursor: 'pointer' }}>
                        <input
                            type="radio"
                            name="tradeType"
                            value="acquire"
                            checked={tradeType === 'acquire'}
                            onChange={e => setTradeType(e.target.value)}
                        />
                        <span><strong>Acquire Only</strong> (1-way transfer)</span>
                    </label>
                    <label style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', cursor: 'pointer' }}>
                        <input
                            type="radio"
                            name="tradeType"
                            value="swap"
                            checked={tradeType === 'swap'}
                            onChange={e => setTradeType(e.target.value)}
                        />
                        <span><strong>Swap Players</strong> (Maintain roster size)</span>
                    </label>
                </div>

                {tradeType === 'swap' && (
                    <div style={{ padding: '1rem', background: 'rgba(0,0,0,0.2)', borderRadius: '6px' }}>
                        <div style={{ marginBottom: '0.5rem', display: 'flex', justifyContent: 'space-between', alignItems: 'flex-end' }}>
                            <label style={{ display: 'block', fontSize: '0.8rem' }}>Select player to send:</label>

                            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                                <label style={{ fontSize: '0.75rem', display: 'flex', alignItems: 'center', gap: '0.25rem', cursor: 'pointer' }}>
                                    <input
                                        type="checkbox"
                                        checked={filterSamePosition}
                                        onChange={e => setFilterSamePosition(e.target.checked)}
                                    />
                                    Match {POSITION_NAMES[targetPlayer.position]}
                                </label>

                                <select
                                    value={swapFilterPosition}
                                    onChange={e => {
                                        setSwapFilterPosition(e.target.value);
                                        setFilterSamePosition(false); // Uncheck "match" if manually filtering
                                    }}
                                    disabled={filterSamePosition}
                                    style={{ padding: '0.25rem', fontSize: '0.75rem', background: 'var(--surface-color)', color: 'var(--text-main)', border: '1px solid var(--border-color)', borderRadius: '4px', width: '80px' }}
                                >
                                    <option value="">All Pos</option>
                                    {POSITION_NAMES.map((n, i) => (
                                        <option key={i} value={i}>{n}</option>
                                    ))}
                                </select>
                            </div>
                        </div>

                        <select
                            value={playerToSwap}
                            onChange={e => setPlayerToSwap(e.target.value)}
                            style={{ width: '100%', padding: '0.5rem', background: 'var(--surface-color)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '4px' }}
                        >
                            <option value="">-- Select Player --</option>
                            {filteredRoster.map(p => (
                                <option key={p.id} value={p.id}>{p.firstName} {p.lastName} ({POSITION_NAMES[p.position]} - OVR {p.attributes.ovr})</option>
                            ))}
                            {filteredRoster.length === 0 && <option disabled>No players match filter</option>}
                        </select>
                    </div>
                )}

                <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end', marginTop: '1rem' }}>
                    <button onClick={onCancel} className="btn btn-secondary">Cancel</button>
                    <button
                        onClick={() => onConfirm({ type: tradeType, swapPlayerId: playerToSwap })}
                        className="btn btn-primary"
                        disabled={tradeType === 'swap' && !playerToSwap}
                    >
                        Execute Trade
                    </button>
                </div>
            </div>
        </div>
    );
}

function FantasyDraftPanel({ fantasyTeams, selectedTeam, onSelectTeam, allTeams, onDraftPlayer, isDrafting }) {
    const [scoutTeamId, setScoutTeamId] = useState("");
    const [scoutPlayers, setScoutPlayers] = useState([]);
    const [loadingPlayers, setLoadingPlayers] = useState(false);
    const [myRoster, setMyRoster] = useState([]);
    const [tradeModalPlayer, setTradeModalPlayer] = useState(null);
    const [positionFilter, setPositionFilter] = useState("");

    const handleTradeConfirm = (options) => {
        if (!tradeModalPlayer) return;

        // options: { type: 'acquire' | 'swap', swapPlayerId: int }
        if (options.type === 'swap') {
            const swapPlayer = myRoster.find(p => p.id == options.swapPlayerId);
            if (swapPlayer) {
                onDraftPlayer(tradeModalPlayer, null, swapPlayer.id);
            }
        } else {
            // Acquire only
            onDraftPlayer(tradeModalPlayer);
        }
        setTradeModalPlayer(null);
    }

    // Reset filter when team changes
    useEffect(() => {
        setPositionFilter("");
    }, [scoutTeamId]);

    // Auto-load players when team selected
    useEffect(() => {
        if (!scoutTeamId) {
            setScoutPlayers([]);
            return;
        }

        const loadRoster = async () => {
            setLoadingPlayers(true);
            try {
                const res = await teamsApi.getRoster(scoutTeamId);
                setScoutPlayers(res.data);
            } catch (e) {
                console.error(e);
            } finally {
                setLoadingPlayers(false);
            }
        }
        loadRoster();
    }, [scoutTeamId]);

    const filteredScoutPlayers = scoutPlayers.filter(p => {
        if (!positionFilter) return true;
        return p.position === parseInt(positionFilter);
    });

    // Load fantasy team roster when selected
    useEffect(() => {
        if (!selectedTeam) {
            setMyRoster([]);
            return;
        }
        const loadMyRoster = async () => {
            try {
                const res = await teamsApi.getRoster(selectedTeam.id);
                setMyRoster(res.data);
            } catch (e) { console.error(e); }
        }
        loadMyRoster();
    }, [selectedTeam, isDrafting]); // Reload when drafting happens

    const handleUpdateTeamName = async (newName, newNickName) => {
        if (!selectedTeam) return;
        try {
            const updatedTeam = { ...selectedTeam, name: newName, nickName: newNickName };
            await teamsApi.update(updatedTeam);
            onSelectTeam(updatedTeam); // Update parent state
            alert("Team name updated!");
        } catch (e) {
            alert("Error updating team: " + e.message);
        }
    }

    // Filter teams to show interesting ones first, or just show all
    // User requested "Apply mostly to .ROS files because those teams are more ripe".
    // If fantasyTeams is empty, we fallback to all teams.
    const teamsToShow = (fantasyTeams && fantasyTeams.length > 0) ? fantasyTeams : allTeams;

    // Determine if scout team is FA
    const scoutTeam = allTeams.find(t => t.id == scoutTeamId);
    const isFATeam = scoutTeam?.type === 1; // TeamType.FA

    return (
        <div style={{ display: 'flex', gap: '1rem', flex: 1, minHeight: 0 }}>
            {/* Left: Your Team */}
            <div className="glass-panel" style={{ flex: 1, display: 'flex', flexDirection: 'column', gap: '1rem', padding: '1rem' }}>
                <h3 style={{ margin: 0 }}>Step 1: Manage Team</h3>
                <div style={{ fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                    Select a team to manage. You can rename it and fill its roster.
                </div>

                <select
                    value={selectedTeam?.id || ""}
                    onChange={e => onSelectTeam(allTeams.find(t => t.id == e.target.value))}
                    style={{ width: '100%', padding: '0.75rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                >
                    <option value="">Select Team...</option>
                    {teamsToShow.map(t => (
                        <option key={t.id} value={t.id}>{t.name} {t.nickName} ({t.type === 2 ? 'Historic' : t.type === 7 ? 'Europe' : 'Other'})</option>
                    ))}
                    {fantasyTeams && fantasyTeams.length > 0 && <option disabled>──────────</option>}
                    {fantasyTeams && fantasyTeams.length > 0 && allTeams.filter(t => !fantasyTeams.find(ft => ft.id === t.id)).map(t => (
                        <option key={t.id} value={t.id}>{t.name} {t.nickName}</option>
                    ))}
                </select>

                {selectedTeam && (
                    <div style={{ marginTop: '0.5rem', display: 'flex', flexDirection: 'column', gap: '0.5rem' }}>
                        <label style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>Edit Team Name</label>
                        <div style={{ display: 'flex', gap: '0.5rem' }}>
                            <input
                                type="text"
                                defaultValue={selectedTeam.name}
                                id="teamNameInput"
                                placeholder="City"
                                style={{ flex: 1, padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '4px' }}
                            />
                            <input
                                type="text"
                                defaultValue={selectedTeam.nickName}
                                id="teamNickLinkInput"
                                placeholder="Mascot"
                                style={{ flex: 1, padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '4px' }}
                            />
                            <button
                                className="btn btn-secondary"
                                onClick={() => handleUpdateTeamName(
                                    document.getElementById('teamNameInput').value,
                                    document.getElementById('teamNickLinkInput').value
                                )}
                            >
                                Save
                            </button>
                        </div>
                    </div>
                )}

                {selectedTeam && (
                    <div style={{ flex: 1, minHeight: 0, display: 'flex', flexDirection: 'column', marginTop: '1rem' }}>
                        <div style={{ fontWeight: 'bold', color: '#27ae60', marginBottom: '0.5rem' }}>Current Roster ({myRoster.length})</div>
                        <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px' }}>
                            <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                                <tbody>
                                    {myRoster.map(p => (
                                        <tr key={p.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                            <td style={{ padding: '0.25rem 0.5rem', fontSize: '0.8rem' }}>{p.firstName} {p.lastName}</td>
                                            <td style={{ padding: '0.25rem 0.5rem', fontSize: '0.8rem' }}>{POSITION_NAMES[p.position]}</td>
                                            <td style={{ padding: '0.25rem 0.5rem', fontSize: '0.8rem', fontWeight: 'bold' }}>{p.attributes.ovr}</td>
                                            <td style={{ padding: '0.25rem 0.5rem', textAlign: 'right' }}>
                                                <button
                                                    onClick={() => {
                                                        const faTeam = allTeams.find(t => t.type === 1); // TeamType.FA = 1
                                                        if (faTeam) {
                                                            // Execute trade to FA
                                                            onDraftPlayer({ ...p, teamId: selectedTeam.id }, faTeam.id); // Hack: reusing draft player but specifying FA as target
                                                        } else {
                                                            alert("Could not find Free Agents pool to drop player to.");
                                                        }
                                                    }}
                                                    style={{
                                                        background: 'rgba(231, 76, 60, 0.2)',
                                                        color: '#e74c3c',
                                                        border: 'none',
                                                        padding: '0.15rem 0.4rem',
                                                        borderRadius: '3px',
                                                        cursor: 'pointer',
                                                        fontSize: '0.7rem'
                                                    }}
                                                >
                                                    Drop
                                                </button>
                                            </td>
                                        </tr>
                                    ))}
                                </tbody>
                            </table>
                        </div>
                    </div>
                )}
            </div>

            {/* Right: Player Pool */}
            <div className="glass-panel" style={{ flex: 2, display: 'flex', flexDirection: 'column', gap: '1rem', padding: '1rem' }}>
                <h3 style={{ margin: 0 }}>Step 2: Draft Players</h3>

                <div style={{ display: 'flex', gap: '1rem' }}>
                    <div style={{ flex: 1 }}>
                        <label style={{ display: 'block', fontSize: '0.8rem', color: 'var(--text-muted)', marginBottom: '0.25rem' }}>Source Team</label>
                        <select
                            value={scoutTeamId}
                            onChange={e => setScoutTeamId(e.target.value)}
                            style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        >
                            <option value="">Select Team to Scout...</option>
                            {allTeams.map(t => (
                                <option key={t.id} value={t.id}>{t.name} {t.nickName}</option>
                            ))}
                        </select>
                    </div>
                    <div style={{ width: '150px' }}>
                        <label style={{ display: 'block', fontSize: '0.8rem', color: 'var(--text-muted)', marginBottom: '0.25rem' }}>Position</label>
                        <select
                            value={positionFilter}
                            onChange={e => setPositionFilter(e.target.value)}
                            style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}
                        >
                            <option value="">All</option>
                            {POSITION_NAMES.map((p, idx) => (
                                <option key={idx} value={idx}>{p}</option>
                            ))}
                        </select>
                    </div>
                </div>

                <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px' }}>
                    {loadingPlayers ? (
                        <div style={{ padding: '2rem', textAlign: 'center' }}>Loading roster...</div>
                    ) : (
                        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                            <thead style={{ position: 'sticky', top: 0, background: 'var(--surface-color)' }}>
                                <tr>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.75rem' }}>Name</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'left', fontSize: '0.75rem' }}>Pos</th>
                                    <th style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.75rem' }}>OVR</th>
                                    <th style={{ padding: '0.5rem', width: '80px' }}></th>
                                </tr>
                            </thead>
                            <tbody>
                                {filteredScoutPlayers.map(player => (
                                    <tr key={player.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                        <td style={{ padding: '0.5rem', fontSize: '0.85rem', fontWeight: '500' }}>{player.firstName} {player.lastName}</td>
                                        <td style={{ padding: '0.5rem', fontSize: '0.85rem' }}>{POSITION_NAMES[player.position] || player.position}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.85rem', fontWeight: 'bold', color: player.attributes.ovr >= 90 ? '#27ae60' : player.attributes.ovr >= 80 ? '#f39c12' : player.attributes.ovr >= 70 ? '#e67e22' : '#c0392b' }}>{player.attributes.ovr}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'center' }}>
                                            <button
                                                onClick={() => setTradeModalPlayer(player)}
                                                disabled={!selectedTeam || isDrafting}
                                                style={{
                                                    background: 'var(--primary-color)',
                                                    color: 'white',
                                                    border: 'none',
                                                    padding: '0.25rem 0.75rem',
                                                    borderRadius: '4px',
                                                    cursor: selectedTeam ? 'pointer' : 'not-allowed',
                                                    fontSize: '0.75rem',
                                                    opacity: selectedTeam ? 1 : 0.5
                                                }}
                                            >
                                                {isFATeam ? 'Draft' : 'Trade'}
                                            </button>
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    )}
                    {scoutTeamId && filteredScoutPlayers.length === 0 && !loadingPlayers && (
                        <div style={{ padding: '2rem', textAlign: 'center', color: 'var(--text-muted)' }}>
                            {scoutPlayers.length > 0 ? "No players in this position" : "No players found"}
                        </div>
                    )}

                    {tradeModalPlayer && (
                        <TradeOptionModal
                            targetPlayer={tradeModalPlayer}
                            myRoster={myRoster}
                            onConfirm={handleTradeConfirm}
                            onCancel={() => setTradeModalPlayer(null)}
                            isFA={isFATeam}
                        />
                    )}
                </div>
            </div>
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
                                    <th style={{ padding: '0.5rem', width: '80px' }}></th>
                                </tr>
                            </thead>
                            <tbody>
                                {players.map(player => (
                                    <tr key={player.id} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                        <td style={{ padding: '0.5rem', fontSize: '0.85rem', fontWeight: '500' }}>{player.firstName} {player.lastName}</td>
                                        <td style={{ padding: '0.5rem', fontSize: '0.85rem' }}>{POSITION_NAMES[player.position] || player.position}</td>
                                        <td style={{ padding: '0.5rem', textAlign: 'right', fontSize: '0.85rem', fontWeight: 'bold', color: player.attributes.ovr >= 90 ? '#27ae60' : player.attributes.ovr >= 80 ? '#f39c12' : player.attributes.ovr >= 70 ? '#e67e22' : '#c0392b' }}>{player.attributes.ovr}</td>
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

function PlayerSearchModal({ team, players, searchFilter, searchPosition, onSearchFilterChange, onSearchPositionChange, onSelectPlayer, onClose, mode }) {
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
                        {mode === 'fantasy' ? 'Draft Player' : `Add Player from ${team?.name} ${team?.nickName}`}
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
