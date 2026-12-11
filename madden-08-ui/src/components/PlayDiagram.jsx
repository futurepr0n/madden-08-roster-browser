import React, { useMemo } from 'react';

// Available field styles with their corresponding image files
export const FIELD_STYLES = {
    default: { label: 'Default (Green)', image: null },
    blank: { label: 'Blank Field', image: '/resources/field_blank_resized.jpg' },
    offense: { label: 'Offense View', image: '/resources/field_blank_resized_Offense.jpg' },
    green: { label: 'Green Field', image: '/resources/field_blank_resized_green.jpg' },
    desaturated: { label: 'Desaturated', image: '/resources/field_blank_resized_Desaturated.jpg' },
    dead: { label: 'Dead Grass', image: '/resources/field_blank_resized_dead.jpg' },
    field2: { label: 'Field 2', image: '/resources/field_2.jpg' },
    lines: { label: 'Lines Only', image: '/resources/field_blank_lines.png' },
    fullLines: { label: 'Full Lines', image: '/resources/field_full_blank_lines.png' }
};

/**
 * PlayDiagram - Renders a football play diagram using SVG
 *
 * Coordinate System (from game data):
 * - Player positions (artx/arty) are in game units centered around (90, 90)
 * - artx: 0 = far left, ~90 = center, ~180 = far right
 * - arty: ~60 = backfield, ~90 = line of scrimmage, ~120 = downfield
 * - Route points (ax/ay) are relative offsets from player position
 * - Negative Y = upfield (toward opponent's end zone)
 * - Positive X = toward the right side
 *
 * For offensive plays, we flip the view so offense faces upward.
 */
export function PlayDiagram({
    play,
    formation,
    width = 300,
    height = 200,
    isOffense = true,
    showRoutes = true,
    showNames = true,
    highlightSlot = null,
    onClick,
    // New props for player integration
    getPlayerForSlot = null,      // Function to get player data for a slot (legacy, uses starter only)
    createPlayerGetter = null,    // Factory function that returns a position-tracking player getter
    showPlayerNames = false,       // Whether to show player names instead of positions
    selectedSlot = null,           // Currently selected slot for editing
    onSlotClick = null,           // Callback when a slot is clicked
    fieldStyle = 'default'        // Field background style (see FIELD_STYLES)
}) {
    // Coordinate transformation: game coords -> SVG coords
    const transform = useMemo(() => {
        // Game field coordinates from SETP data:
        // - artx: 0-180, center at ~90
        // - arty: ~68 = LOS, ~77-83 = backfield (offense behind LOS)
        //
        // For offensive plays (offense at bottom looking up):
        // - Backfield (higher arty) should be at BOTTOM of screen (higher SVG Y)
        // - LOS (lower arty) should be in middle
        // - Routes going upfield (negative ay offset) go toward TOP

        const fieldWidth = 180;
        const fieldHeight = 100;  // Account for routes going upfield

        const scaleX = width / fieldWidth;
        const scaleY = height / fieldHeight;
        const scale = Math.min(scaleX, scaleY);

        // Center horizontally
        const offsetX = (width - fieldWidth * scale) / 2;

        // For offense: position LOS in lower third so routes have room to go up
        // For defense: position LOS in upper third
        const losPosition = isOffense ? height * 0.65 : height * 0.35;

        return {
            // Transform artx to SVG X (left-right stays the same)
            x: (artx) => offsetX + (artx * scale),

            // Transform arty to SVG Y
            // For offense: higher arty (backfield) = higher SVG Y (bottom)
            //              lower arty (downfield) = lower SVG Y (top)
            // LOS is at arty ~68
            y: (arty) => {
                const losArty = 68;  // LOS in game coordinates
                const yFromLos = (arty - losArty) * scale;
                return isOffense
                    ? losPosition + yFromLos     // Offense: backfield below LOS
                    : losPosition - yFromLos;    // Defense: backfield above LOS (flipped)
            },

            // Scale factor for route offsets
            routeScale: scale,

            // Y direction multiplier for route offsets
            // Negative yOffset = upfield
            // For offense: upfield = toward top = decrease SVG Y = multiply by +1
            // For defense: upfield = toward bottom = increase SVG Y = multiply by -1
            yDir: isOffense ? 1 : -1,

            losY: losPosition
        };
    }, [width, height, isOffense]);

    // Get slots from play (new format) or fall back to formation slots
    const slots = useMemo(() => {
        // New format: play.slots contains everything
        if (play?.slots && Array.isArray(play.slots)) {
            return play.slots;
        }

        // Legacy format: separate slots from formation, routes from play
        if (formation?.slots) {
            const formSlots = formation.slots || [];
            const routes = play?.routes || [];

            return formSlots.map((slot, i) => {
                const route = routes.find(r => r.slotIndex === i);
                return {
                    slot: i,
                    artx: slot.x ?? slot.artx ?? 90,
                    arty: slot.y ?? slot.arty ?? 90,
                    hasRoute: route?.points?.length > 0,
                    routePoints: route?.points || []
                };
            });
        }

        return [];
    }, [play, formation]);

    // Generate path from route points (relative offsets from player position)
    const generateRoutePath = (slot) => {
        if (!slot.hasRoute || !slot.routePoints?.length) return null;

        const startX = transform.x(slot.artx);
        const startY = transform.y(slot.arty);

        let pathD = `M ${startX} ${startY}`;
        let currentX = startX;
        let currentY = startY;

        for (const point of slot.routePoints) {
            // Route points are relative offsets
            // ax is horizontal offset, ay is vertical offset
            // For offense: negative ay = upfield, positive ay = backfield
            const dx = point.xOffset * transform.routeScale;
            const dy = point.yOffset * transform.routeScale * transform.yDir;

            const nextX = currentX + dx;
            const nextY = currentY + dy;

            // Check for bezier control points (au/av)
            if (point.controlU !== undefined && point.controlV !== undefined &&
                (point.controlU !== 0 || point.controlV !== 0)) {
                // Quadratic bezier with control point
                const ctrlX = currentX + (point.controlU * transform.routeScale);
                const ctrlY = currentY + (point.controlV * transform.routeScale * transform.yDir);
                pathD += ` Q ${ctrlX} ${ctrlY} ${nextX} ${nextY}`;
            } else {
                // Simple line segment
                pathD += ` L ${nextX} ${nextY}`;
            }

            currentX = nextX;
            currentY = nextY;
        }

        return {
            path: pathD,
            endX: currentX,
            endY: currentY
        };
    };

    // Position labels based on slot and position type
    const getPositionLabel = (slot) => {
        // Use equipment position (epos) if available for accurate position
        const epos = slot.epos ?? slot.slot;

        if (isOffense) {
            // Offensive positions by common epos values
            const offenseLabels = {
                0: 'QB', 1: 'HB', 2: 'FB', 3: 'WR', 4: 'WR', 5: 'TE',
                6: 'LT', 7: 'LG', 8: 'C', 9: 'RG', 10: 'RT',
                13: 'FB', 15: 'TE', 16: 'WR', 17: 'WR', 20: 'HB'
            };
            return offenseLabels[epos] || (slot.slot < 6 ? 'SK' : 'OL');
        } else {
            const defenseLabels = {
                0: 'LE', 1: 'DT', 2: 'DT', 3: 'RE', 4: 'LOLB', 5: 'MLB',
                6: 'ROLB', 7: 'CB', 8: 'SS', 9: 'FS', 10: 'CB'
            };
            return defenseLabels[slot.slot] || 'DB';
        }
    };

    // Determine if this is a skill position (gets circle marker)
    const isSkillPosition = (slot) => {
        if (isOffense) {
            // Skill positions: QB, HB, FB, WR, TE (slots 0-5 typically)
            return slot.slot <= 5;
        } else {
            // All defensive players get circles
            return true;
        }
    };

    // Color scheme
    const colors = {
        field: '#2d5a2d',
        fieldLines: '#3d7a3d',
        lineOfScrimmage: '#ffcc00',
        hashMarks: '#4a8a4a',
        // Route colors by priority/type
        primaryRoute: '#ff8800',      // Orange for primary receivers
        secondaryRoute: '#ffdd00',    // Yellow for secondary
        blockingRoute: '#88ccff',     // Light blue for blockers
        text: '#ffffff',
        playerMarker: '#ffffff',
        playerFill: isOffense ? '#2266cc' : '#cc2222'
    };

    // Determine route color based on slot and route characteristics
    const getRouteColor = (slot) => {
        if (!slot.hasRoute) return colors.blockingRoute;

        // Skill positions with significant routes get primary color
        if (isSkillPosition(slot) && slot.routePoints?.length > 1) {
            // Check if route goes significant distance
            const totalDist = slot.routePoints.reduce((sum, pt) =>
                sum + Math.abs(pt.xOffset || 0) + Math.abs(pt.yOffset || 0), 0);
            if (totalDist > 15) return colors.primaryRoute;
            if (totalDist > 5) return colors.secondaryRoute;
        }
        return colors.blockingRoute;
    };

    // Line of scrimmage Y position (from transform)
    const losY = transform.losY;

    // Get field background image URL
    const fieldImageUrl = FIELD_STYLES[fieldStyle]?.image || null;

    // Create a player map for this render, tracking position occurrences
    // This ensures WR1, WR2, WR3 get different players
    const playerMap = useMemo(() => {
        const map = new Map();
        if (!showPlayerNames) return map;

        // If we have a createPlayerGetter factory, use it for proper occurrence tracking
        if (createPlayerGetter) {
            const getter = createPlayerGetter();
            // Pre-populate map by iterating through slots IN ORDER
            for (const slot of slots) {
                const playerData = getter(slot);
                map.set(slot.slot, playerData);
            }
        } else if (getPlayerForSlot) {
            // Fallback to legacy getter (returns same player for same position)
            for (const slot of slots) {
                const playerData = getPlayerForSlot(slot);
                map.set(slot.slot, playerData);
            }
        }
        return map;
    }, [slots, showPlayerNames, createPlayerGetter, getPlayerForSlot]);

    return (
        <svg
            width={width}
            height={height}
            viewBox={`0 0 ${width} ${height}`}
            style={{ backgroundColor: colors.field, borderRadius: '4px', cursor: onClick ? 'pointer' : 'default' }}
            onClick={onClick}
        >
            {/* Background field image */}
            {fieldImageUrl && (
                <image
                    href={fieldImageUrl}
                    x="0"
                    y="0"
                    width={width}
                    height={height}
                    preserveAspectRatio="none"
                />
            )}

            {/* Definitions */}
            <defs>
                <marker
                    id="arrowhead-orange"
                    markerWidth="8"
                    markerHeight="6"
                    refX="7"
                    refY="3"
                    orient="auto"
                >
                    <polygon points="0 0, 8 3, 0 6" fill={colors.primaryRoute} />
                </marker>
                <marker
                    id="arrowhead-yellow"
                    markerWidth="8"
                    markerHeight="6"
                    refX="7"
                    refY="3"
                    orient="auto"
                >
                    <polygon points="0 0, 8 3, 0 6" fill={colors.secondaryRoute} />
                </marker>
                <marker
                    id="arrowhead-blue"
                    markerWidth="8"
                    markerHeight="6"
                    refX="7"
                    refY="3"
                    orient="auto"
                >
                    <polygon points="0 0, 8 3, 0 6" fill={colors.blockingRoute} />
                </marker>
            </defs>

            {/* Field yard lines */}
            {[-20, -10, 0, 10, 20].map((offset, i) => {
                const y = losY + (offset * transform.routeScale * transform.yDir);
                if (y < 0 || y > height) return null;
                return (
                    <line
                        key={`yard-${i}`}
                        x1={0}
                        y1={y}
                        x2={width}
                        y2={y}
                        stroke={colors.hashMarks}
                        strokeWidth="1"
                        opacity="0.3"
                    />
                );
            })}

            {/* Hash marks (vertical) */}
            {[0.33, 0.5, 0.67].map((pct, i) => (
                <line
                    key={`hash-${i}`}
                    x1={width * pct}
                    y1={0}
                    x2={width * pct}
                    y2={height}
                    stroke={colors.hashMarks}
                    strokeWidth="1"
                    strokeDasharray="4,8"
                    opacity="0.2"
                />
            ))}

            {/* Line of scrimmage */}
            <line
                x1={0}
                y1={losY}
                x2={width}
                y2={losY}
                stroke={colors.lineOfScrimmage}
                strokeWidth="2"
                opacity="0.7"
            />

            {/* Routes - draw first so players are on top */}
            {showRoutes && slots.map(slot => {
                if (!slot.hasRoute) return null;
                const routeData = generateRoutePath(slot);
                if (!routeData) return null;

                const routeColor = getRouteColor(slot);
                const isHighlighted = highlightSlot !== null && slot.slot === highlightSlot;
                const markerId = routeColor === colors.primaryRoute ? 'arrowhead-orange' :
                                 routeColor === colors.secondaryRoute ? 'arrowhead-yellow' :
                                 'arrowhead-blue';

                return (
                    <path
                        key={`route-${slot.slot}`}
                        d={routeData.path}
                        fill="none"
                        stroke={isHighlighted ? '#ffffff' : routeColor}
                        strokeWidth={isHighlighted ? 3 : 2}
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        markerEnd={`url(#${markerId})`}
                        opacity={isHighlighted ? 1 : 0.9}
                    />
                );
            })}

            {/* Player markers */}
            {slots.map(slot => {
                const x = transform.x(slot.artx);
                const y = transform.y(slot.arty);
                const isHighlighted = highlightSlot !== null && slot.slot === highlightSlot;
                const isSelected = selectedSlot !== null && slot.slot === selectedSlot;
                const isSkill = isSkillPosition(slot);
                const markerSize = (isHighlighted || isSelected) ? 10 : 8;

                // Get player data from precomputed map
                const playerData = playerMap.get(slot.slot);

                // Determine stroke color based on selection state
                const strokeColor = isSelected ? '#00ff00' :  // Green for selected
                                   isHighlighted ? colors.primaryRoute :
                                   colors.playerMarker;

                return (
                    <g
                        key={`player-${slot.slot}`}
                        style={{ cursor: onSlotClick ? 'pointer' : 'default' }}
                        onClick={(e) => {
                            if (onSlotClick) {
                                e.stopPropagation();
                                onSlotClick(slot);
                            }
                        }}
                    >
                        {isSkill ? (
                            // Circle for skill positions
                            <circle
                                cx={x}
                                cy={y}
                                r={markerSize / 2}
                                fill={colors.playerFill}
                                stroke={strokeColor}
                                strokeWidth={(isHighlighted || isSelected) ? 2 : 1.5}
                            />
                        ) : (
                            // Rectangle for linemen
                            <rect
                                x={x - markerSize / 2}
                                y={y - markerSize / 2.5}
                                width={markerSize}
                                height={markerSize / 1.25}
                                fill={colors.playerFill}
                                stroke={strokeColor}
                                strokeWidth={(isHighlighted || isSelected) ? 2 : 1.5}
                            />
                        )}

                        {/* Player name or position label */}
                        {showNames && (
                            <text
                                x={x}
                                y={y + markerSize + 8}
                                fill={colors.text}
                                fontSize="7"
                                textAnchor="middle"
                                fontFamily="Arial, sans-serif"
                                fontWeight="bold"
                            >
                                {showPlayerNames && playerData
                                    ? playerData.name
                                    : getPositionLabel(slot)}
                            </text>
                        )}

                        {/* OVR badge when player is shown */}
                        {showPlayerNames && playerData && playerData.ovr > 0 && (
                            <g>
                                <circle
                                    cx={x + markerSize / 2 + 4}
                                    cy={y - markerSize / 2 - 2}
                                    r={5}
                                    fill={playerData.ovr >= 90 ? '#22c55e' :
                                          playerData.ovr >= 80 ? '#3b82f6' :
                                          playerData.ovr >= 70 ? '#eab308' : '#ef4444'}
                                />
                                <text
                                    x={x + markerSize / 2 + 4}
                                    y={y - markerSize / 2}
                                    fill="#ffffff"
                                    fontSize="5"
                                    textAnchor="middle"
                                    fontFamily="Arial, sans-serif"
                                    fontWeight="bold"
                                >
                                    {playerData.ovr}
                                </text>
                            </g>
                        )}
                    </g>
                );
            })}

            {/* Play name */}
            {(play?.name || play?.Name) && (
                <text
                    x={width / 2}
                    y={14}
                    fill={colors.text}
                    fontSize="11"
                    textAnchor="middle"
                    fontWeight="bold"
                    fontFamily="Arial, sans-serif"
                >
                    {play.name || play.Name}
                </text>
            )}

            {/* Formation name */}
            {(formation?.name || formation?.Name) && (
                <text
                    x={width / 2}
                    y={height - 6}
                    fill={colors.text}
                    fontSize="9"
                    textAnchor="middle"
                    opacity="0.6"
                    fontFamily="Arial, sans-serif"
                >
                    {formation.name || formation.Name}
                </text>
            )}
        </svg>
    );
}

/**
 * PlayDiagramGrid - Renders multiple play diagrams in a responsive grid
 */
export function PlayDiagramGrid({
    plays,
    formations,
    columnsPerRow = 3,
    diagramWidth = 220,
    diagramHeight = 160,
    isOffense = true,
    onSelectPlay,
    selectedPlayId,
    getPlayerForSlot = null,
    createPlayerGetter = null,
    showPlayerNames = false
}) {
    // Group formations by ID for quick lookup
    const formationMap = useMemo(() => {
        const map = new Map();
        for (const f of (formations || [])) {
            const id = f.formationId ?? f.FormationId;
            if (id !== undefined) map.set(id, f);
        }
        return map;
    }, [formations]);

    return (
        <div style={{
            display: 'grid',
            gridTemplateColumns: `repeat(auto-fill, minmax(${diagramWidth + 20}px, 1fr))`,
            gap: '1rem',
            padding: '1rem'
        }}>
            {(plays || []).map(play => {
                const playId = play.playId ?? play.PlayId ?? play.record ?? play.Record;
                const formationId = play.formationId ?? play.FormationId;
                const formation = formationMap.get(formationId);
                const isSelected = selectedPlayId === playId;

                return (
                    <div
                        key={playId}
                        style={{
                            border: isSelected ? '2px solid var(--accent-color)' : '1px solid var(--glass-border)',
                            borderRadius: '8px',
                            padding: '0.5rem',
                            cursor: 'pointer',
                            background: isSelected ? 'var(--surface-color)' : 'transparent',
                            transition: 'all 0.15s ease'
                        }}
                        onClick={() => onSelectPlay?.(play)}
                    >
                        <PlayDiagram
                            play={play}
                            formation={formation}
                            width={diagramWidth}
                            height={diagramHeight}
                            isOffense={isOffense}
                            showRoutes={true}
                            showNames={false}
                            getPlayerForSlot={getPlayerForSlot}
                            createPlayerGetter={createPlayerGetter}
                            showPlayerNames={showPlayerNames}
                        />
                    </div>
                );
            })}
        </div>
    );
}

/**
 * EmptyPlayDiagram - Placeholder when no play data is available
 */
export function EmptyPlayDiagram({ width = 300, height = 200, message = "No play data" }) {
    return (
        <svg
            width={width}
            height={height}
            viewBox={`0 0 ${width} ${height}`}
            style={{ backgroundColor: '#2d5a2d', borderRadius: '4px' }}
        >
            <text
                x={width / 2}
                y={height / 2}
                fill="#ffffff"
                fontSize="14"
                textAnchor="middle"
                opacity="0.5"
            >
                {message}
            </text>
        </svg>
    );
}

export default PlayDiagram;
