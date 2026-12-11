import React from 'react';

// Position mapping: epos value -> position name
const EPOS_TO_POSITION = {
    0: 'QB', 1: 'HB', 2: 'FB', 3: 'WR', 4: 'WR', 5: 'TE',
    6: 'LT', 7: 'LG', 8: 'C', 9: 'RG', 10: 'RT',
    13: 'FB', 15: 'TE', 16: 'WR', 17: 'WR', 20: 'HB'
};

/**
 * PlayRosterTable - Displays all 11 players in a play with their assignments
 *
 * Shows slot number, position, player name, jersey number, OVR, depth, and assignment type
 */
export function PlayRosterTable({
    slots,
    createPlayerGetter,
    isOffense = true,
    selectedSlot = null,
    onSlotClick = null
}) {
    if (!slots || slots.length === 0) return null;

    // Create a fresh player getter to track position occurrences
    const getPlayer = createPlayerGetter ? createPlayerGetter() : () => null;

    // Get position label
    const getPositionLabel = (slot) => {
        if (isOffense) {
            return EPOS_TO_POSITION[slot.epos] || 'UNK';
        }
        const defLabels = {
            0: 'LE', 1: 'DT', 2: 'DT', 3: 'RE', 4: 'LOLB', 5: 'MLB',
            6: 'ROLB', 7: 'CB', 8: 'SS', 9: 'FS', 10: 'CB'
        };
        return defLabels[slot.slot] || 'DB';
    };

    // Get assignment description
    const getAssignment = (slot) => {
        if (!slot.hasRoute || !slot.routePoints?.length) {
            return { type: 'Block', color: '#6b7280' };
        }

        // Calculate total route distance to determine route significance
        const totalDist = slot.routePoints.reduce((sum, pt) =>
            sum + Math.abs(pt.xOffset || 0) + Math.abs(pt.yOffset || 0), 0);

        if (totalDist > 15) {
            return { type: 'Route', color: '#f97316' };
        } else if (totalDist > 5) {
            return { type: 'Short Route', color: '#eab308' };
        } else {
            return { type: 'Check/Flat', color: '#22c55e' };
        }
    };

    return (
        <div style={{
            width: '100%',
            maxWidth: '450px',
            marginTop: '1rem',
            background: 'var(--surface-color)',
            borderRadius: '8px',
            overflow: 'hidden',
            border: '1px solid var(--glass-border)'
        }}>
            <div style={{
                padding: '0.5rem 0.75rem',
                borderBottom: '1px solid var(--glass-border)',
                background: 'rgba(255,255,255,0.03)',
                fontSize: '0.75rem',
                fontWeight: '600',
                textTransform: 'uppercase',
                letterSpacing: '0.05em',
                color: 'var(--text-muted)'
            }}>
                Player Assignments
            </div>
            <table style={{
                width: '100%',
                borderCollapse: 'collapse',
                fontSize: '0.8rem'
            }}>
                <thead>
                    <tr style={{
                        background: 'rgba(255,255,255,0.03)',
                        borderBottom: '1px solid var(--glass-border)'
                    }}>
                        <th style={headerStyle}>#</th>
                        <th style={headerStyle}>Pos</th>
                        <th style={{ ...headerStyle, textAlign: 'left' }}>Player</th>
                        <th style={headerStyle}>OVR</th>
                        <th style={headerStyle}>Depth</th>
                        <th style={{ ...headerStyle, textAlign: 'left' }}>Assignment</th>
                    </tr>
                </thead>
                <tbody>
                    {slots.map((slot, idx) => {
                        const player = getPlayer(slot);
                        const assignment = getAssignment(slot);
                        const isSelected = selectedSlot === slot.slot;

                        return (
                            <tr
                                key={slot.slot}
                                onClick={() => onSlotClick?.(slot)}
                                style={{
                                    borderBottom: '1px solid var(--glass-border)',
                                    background: isSelected
                                        ? 'rgba(74, 144, 217, 0.15)'
                                        : idx % 2 === 0 ? 'transparent' : 'rgba(255,255,255,0.02)',
                                    cursor: onSlotClick ? 'pointer' : 'default',
                                    transition: 'background 0.1s ease'
                                }}
                                onMouseEnter={(e) => {
                                    if (!isSelected) e.currentTarget.style.background = 'rgba(255,255,255,0.05)';
                                }}
                                onMouseLeave={(e) => {
                                    if (!isSelected) e.currentTarget.style.background = idx % 2 === 0 ? 'transparent' : 'rgba(255,255,255,0.02)';
                                }}
                            >
                                <td style={{ ...cellStyle, textAlign: 'center', color: 'var(--text-muted)' }}>
                                    {slot.slot}
                                </td>
                                <td style={{ ...cellStyle, textAlign: 'center', fontWeight: '600' }}>
                                    {getPositionLabel(slot)}
                                </td>
                                <td style={{ ...cellStyle, textAlign: 'left' }}>
                                    {player?.fullName || (
                                        <span style={{ color: 'var(--text-muted)', fontStyle: 'italic' }}>
                                            {getPositionLabel(slot)}
                                        </span>
                                    )}
                                    {player?.jerseyNumber && (
                                        <span style={{ color: 'var(--text-muted)', marginLeft: '0.5rem', fontSize: '0.7rem' }}>
                                            #{player.jerseyNumber}
                                        </span>
                                    )}
                                </td>
                                <td style={{ ...cellStyle, textAlign: 'center' }}>
                                    {player?.ovr ? (
                                        <span style={{
                                            padding: '0.125rem 0.375rem',
                                            borderRadius: '3px',
                                            fontSize: '0.7rem',
                                            fontWeight: '600',
                                            background: player.ovr >= 90 ? 'rgba(34, 197, 94, 0.2)' :
                                                       player.ovr >= 80 ? 'rgba(59, 130, 246, 0.2)' :
                                                       player.ovr >= 70 ? 'rgba(234, 179, 8, 0.2)' : 'rgba(239, 68, 68, 0.2)',
                                            color: player.ovr >= 90 ? '#22c55e' :
                                                   player.ovr >= 80 ? '#3b82f6' :
                                                   player.ovr >= 70 ? '#eab308' : '#ef4444'
                                        }}>
                                            {player.ovr}
                                        </span>
                                    ) : (
                                        <span style={{ color: 'var(--text-muted)' }}>-</span>
                                    )}
                                </td>
                                <td style={{ ...cellStyle, textAlign: 'center', color: 'var(--text-muted)' }}>
                                    {player?.depth || '-'}
                                </td>
                                <td style={{ ...cellStyle, textAlign: 'left' }}>
                                    <span style={{
                                        padding: '0.125rem 0.5rem',
                                        borderRadius: '3px',
                                        fontSize: '0.7rem',
                                        fontWeight: '500',
                                        background: `${assignment.color}20`,
                                        color: assignment.color
                                    }}>
                                        {assignment.type}
                                    </span>
                                </td>
                            </tr>
                        );
                    })}
                </tbody>
            </table>
        </div>
    );
}

const headerStyle = {
    padding: '0.5rem 0.375rem',
    fontWeight: '600',
    fontSize: '0.7rem',
    textTransform: 'uppercase',
    letterSpacing: '0.03em',
    color: 'var(--text-muted)',
    textAlign: 'center'
};

const cellStyle = {
    padding: '0.5rem 0.375rem'
};

export default PlayRosterTable;
