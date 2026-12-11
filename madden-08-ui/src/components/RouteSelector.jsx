import React, { useState, useMemo, useEffect } from 'react';
import {
    ROUTE_TEMPLATES,
    ROUTE_CATEGORIES,
    POSITION_FILTERS,
    getFilteredRoutes,
    isUnusualRouteForPosition
} from '../data/routeTemplates';
import { FIELD_STYLES } from './PlayDiagram';

// Position mapping for display
const EPOS_TO_POSITION = {
    0: 'QB', 1: 'HB', 2: 'FB', 3: 'WR', 4: 'WR', 5: 'TE',
    6: 'LT', 7: 'LG', 8: 'C', 9: 'RG', 10: 'RT',
    13: 'FB', 15: 'TE', 16: 'WR', 17: 'WR', 20: 'HB'
};

// Route command types from game data
const ROUTE_COMMANDS = {
    0x13: { name: 'Move', color: '#3b82f6' },
    0x14: { name: 'Run', color: '#22c55e' },
    0x1E: { name: 'Hold', color: '#eab308' },
    0x21: { name: 'Zone', color: '#8b5cf6' },
    0x25: { name: 'Block', color: '#6b7280' },
    0x26: { name: 'End', color: '#ef4444' },
    0x33: { name: 'Motion', color: '#f97316' }
};

/**
 * RoutePreview - Mini diagram showing route shape
 */
function RoutePreview({ route, width = 80, height = 60 }) {
    if (!route?.points?.length) {
        return (
            <svg width={width} height={height} style={{ background: '#2d5a2d', borderRadius: '4px' }}>
                <line x1={0} y1={height * 0.7} x2={width} y2={height * 0.7}
                    stroke="#ffcc00" strokeWidth="1" opacity="0.5" />
                <circle cx={width / 2} cy={height * 0.7} r={4} fill="#2266cc" stroke="#fff" strokeWidth="1" />
            </svg>
        );
    }

    // Scale route to fit preview
    const scale = 1.5;
    const centerX = width / 2;
    const startY = height * 0.7;  // Player starts in lower third

    // Build path
    let pathD = `M ${centerX} ${startY}`;
    let currentX = centerX;
    let currentY = startY;

    for (const point of route.points) {
        const dx = point.xOffset * scale;
        const dy = point.yOffset * scale;  // Negative = upfield = toward top

        const nextX = currentX + dx;
        const nextY = currentY + dy;

        if (point.controlU !== undefined && point.controlV !== undefined &&
            (point.controlU !== 0 || point.controlV !== 0)) {
            const ctrlX = currentX + (point.controlU * scale);
            const ctrlY = currentY + (point.controlV * scale);
            pathD += ` Q ${ctrlX} ${ctrlY} ${nextX} ${nextY}`;
        } else {
            pathD += ` L ${nextX} ${nextY}`;
        }

        currentX = nextX;
        currentY = nextY;
    }

    return (
        <svg width={width} height={height} style={{ background: '#2d5a2d', borderRadius: '4px' }}>
            {/* LOS */}
            <line x1={0} y1={startY} x2={width} y2={startY}
                stroke="#ffcc00" strokeWidth="1" opacity="0.5" />

            {/* Route path */}
            <path
                d={pathD}
                fill="none"
                stroke="#ff8800"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
            />

            {/* Arrow at end */}
            <circle cx={currentX} cy={currentY} r={3} fill="#ff8800" />

            {/* Player marker */}
            <circle cx={centerX} cy={startY} r={4} fill="#2266cc" stroke="#fff" strokeWidth="1" />
        </svg>
    );
}

/**
 * MiniRouteVisualEditor - Small interactive route editor with draggable waypoints
 * Combined with coordinate table for unified editing experience
 *
 * Features:
 * - Drag waypoints to reposition (both X and Y axes)
 * - Single-click on empty canvas area to add a new waypoint at that location
 * - Click on a line segment to add a curve control point
 * - Drag pink diamond control points to shape curves
 * - Coordinates update in real-time
 */
function MiniRouteVisualEditor({ segments, onSegmentChange, onSegmentChangeXY, onSegmentChangeCurve, onAddSegment, width = 280, height = 320, fieldStyle = 'default' }) {
    // Get field background image URL
    const fieldImageUrl = FIELD_STYLES[fieldStyle]?.image || null;
    const svgRef = React.useRef(null);
    const [draggingIndex, setDraggingIndex] = React.useState(null);
    const [draggingControlPoint, setDraggingControlPoint] = React.useState(null);
    const [dragOffset, setDragOffset] = React.useState({ x: 0, y: 0 });
    const [clickStartPos, setClickStartPos] = React.useState(null); // Track where click started
    const [clickStartTime, setClickStartTime] = React.useState(null); // Track when click started
    const [hoveredSegment, setHoveredSegment] = React.useState(null); // Track hovered segment for highlight

    const scale = 2.5; // Slightly larger scale for better visibility
    const centerX = width / 2;
    const startY = height * 0.75; // Player starts lower to show more upfield

    // Calculate waypoint positions (including control points for curves)
    const waypoints = React.useMemo(() => {
        let currentX = centerX;
        let currentY = startY;
        return segments.map((seg, i) => {
            const dx = seg.xOffset * scale;
            const dy = seg.yOffset * scale;
            const nextX = currentX + dx;
            const nextY = currentY + dy;

            // Calculate control point position if present
            let ctrlX = null, ctrlY = null;
            const hasControlPoint = seg.controlU !== undefined && seg.controlV !== undefined &&
                                   (seg.controlU !== 0 || seg.controlV !== 0);
            if (hasControlPoint) {
                ctrlX = currentX + (seg.controlU * scale);
                ctrlY = currentY + (seg.controlV * scale);
            }

            const result = {
                index: i,
                svgX: nextX,
                svgY: nextY,
                startX: currentX,
                startY: currentY,
                ctrlX,
                ctrlY,
                hasControlPoint
            };
            currentX = nextX;
            currentY = nextY;
            return result;
        });
    }, [segments, centerX, startY, scale]);

    // Helper: calculate distance from point to line segment
    const pointToLineDistance = (px, py, x1, y1, x2, y2) => {
        const A = px - x1;
        const B = py - y1;
        const C = x2 - x1;
        const D = y2 - y1;
        const dot = A * C + B * D;
        const lenSq = C * C + D * D;
        let param = lenSq !== 0 ? dot / lenSq : -1;

        let xx, yy;
        if (param < 0) {
            xx = x1;
            yy = y1;
        } else if (param > 1) {
            xx = x2;
            yy = y2;
        } else {
            xx = x1 + param * C;
            yy = y1 + param * D;
        }

        const dx = px - xx;
        const dy = py - yy;
        return { distance: Math.sqrt(dx * dx + dy * dy), t: Math.max(0, Math.min(1, param)), x: xx, y: yy };
    };

    // Find closest segment to a point
    const getClosestSegment = (mouseX, mouseY) => {
        let closestIndex = null;
        let closestDist = 12; // Hit zone in pixels
        let closestPoint = null;

        for (let i = 0; i < waypoints.length; i++) {
            const wp = waypoints[i];
            const result = pointToLineDistance(mouseX, mouseY, wp.startX, wp.startY, wp.svgX, wp.svgY);
            if (result.distance < closestDist) {
                closestDist = result.distance;
                closestIndex = i;
                closestPoint = { x: result.x, y: result.y, t: result.t };
            }
        }

        return closestIndex !== null ? { index: closestIndex, point: closestPoint } : null;
    };

    // Handle mouse down on a waypoint circle (for dragging)
    const handleWaypointMouseDown = (e, index) => {
        e.preventDefault();
        e.stopPropagation();
        const svg = svgRef.current;
        if (!svg) return;
        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left;
        const svgY = e.clientY - rect.top;
        const wp = waypoints[index];
        setDraggingIndex(index);
        setDraggingControlPoint(null);
        setDragOffset({ x: svgX - wp.svgX, y: svgY - wp.svgY });
        setClickStartPos(null); // Clear click tracking when dragging waypoint
    };

    // Handle mouse down on a control point (pink diamond)
    const handleControlPointMouseDown = (e, index) => {
        e.preventDefault();
        e.stopPropagation();
        const svg = svgRef.current;
        if (!svg) return;
        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left;
        const svgY = e.clientY - rect.top;
        const wp = waypoints[index];
        setDraggingControlPoint(index);
        setDraggingIndex(null);
        setDragOffset({ x: svgX - wp.ctrlX, y: svgY - wp.ctrlY });
        setClickStartPos(null);
    };

    // Handle mouse down on the SVG canvas (for click-to-add or segment click)
    const handleCanvasMouseDown = (e) => {
        // Record click position and time for all canvas clicks
        const svg = svgRef.current;
        if (!svg) return;
        const rect = svg.getBoundingClientRect();
        const pos = { x: e.clientX - rect.left, y: e.clientY - rect.top };
        setClickStartPos(pos);
        setClickStartTime(Date.now());
    };

    const handleMouseMove = (e) => {
        const svg = svgRef.current;
        if (!svg) return;
        const rect = svg.getBoundingClientRect();
        const mouseX = e.clientX - rect.left;
        const mouseY = e.clientY - rect.top;

        if (draggingIndex !== null) {
            const svgX = mouseX - dragOffset.x;
            const svgY = mouseY - dragOffset.y;
            const wp = waypoints[draggingIndex];
            const xOffset = Math.round((svgX - wp.startX) / scale);
            const yOffset = Math.round((svgY - wp.startY) / scale);

            // Use the combined XY update to avoid race condition
            if (onSegmentChangeXY) {
                onSegmentChangeXY(
                    draggingIndex,
                    Math.max(-127, Math.min(127, xOffset)),
                    Math.max(-127, Math.min(127, yOffset))
                );
            } else {
                // Fallback to separate calls (may have issues)
                onSegmentChange(draggingIndex, 'xOffset', Math.max(-127, Math.min(127, xOffset)));
                onSegmentChange(draggingIndex, 'yOffset', Math.max(-127, Math.min(127, yOffset)));
            }
        } else if (draggingControlPoint !== null) {
            // Dragging a curve control point
            const svgX = mouseX - dragOffset.x;
            const svgY = mouseY - dragOffset.y;
            const wp = waypoints[draggingControlPoint];
            const controlU = Math.round((svgX - wp.startX) / scale);
            const controlV = Math.round((svgY - wp.startY) / scale);

            if (onSegmentChangeCurve) {
                onSegmentChangeCurve(
                    draggingControlPoint,
                    Math.max(-127, Math.min(127, controlU)),
                    Math.max(-127, Math.min(127, controlV))
                );
            }
        } else if (clickStartPos) {
            // Check if we've moved enough to consider it a drag (not a click)
            const distance = Math.sqrt(Math.pow(mouseX - clickStartPos.x, 2) + Math.pow(mouseY - clickStartPos.y, 2));
            if (distance > 10) {
                // Moved too far - cancel the click-to-add
                setClickStartPos(null);
            }
        } else {
            // Not dragging - check for segment hover
            const closest = getClosestSegment(mouseX, mouseY);
            setHoveredSegment(closest ? closest.index : null);
        }
    };

    const handleMouseUp = (e) => {
        const svg = svgRef.current;
        if (!svg) {
            setDraggingIndex(null);
            setDraggingControlPoint(null);
            setClickStartPos(null);
            setClickStartTime(null);
            return;
        }

        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left;
        const svgY = e.clientY - rect.top;

        // Check if this was a click (not a drag) on empty canvas or segment
        if (clickStartPos && draggingIndex === null && draggingControlPoint === null) {
            // Verify click didn't move much and was quick
            const distance = Math.sqrt(Math.pow(svgX - clickStartPos.x, 2) + Math.pow(svgY - clickStartPos.y, 2));
            const duration = Date.now() - (clickStartTime || 0);

            if (distance < 10 && duration < 500) {
                // Check if we clicked on a segment (to add curve)
                const closest = getClosestSegment(svgX, svgY);

                if (closest && onSegmentChangeCurve) {
                    // Clicked on a segment - add/toggle curve control point
                    const seg = segments[closest.index];
                    const wp = waypoints[closest.index];

                    if (seg.controlU !== 0 || seg.controlV !== 0) {
                        // Already has curve - remove it
                        onSegmentChangeCurve(closest.index, 0, 0);
                    } else {
                        // Add curve at click position
                        const controlU = Math.round((closest.point.x - wp.startX) / scale);
                        const controlV = Math.round((closest.point.y - wp.startY) / scale);
                        onSegmentChangeCurve(
                            closest.index,
                            Math.max(-127, Math.min(127, controlU)),
                            Math.max(-127, Math.min(127, controlV))
                        );
                    }
                } else if (onAddSegment && segments.length < 5) {
                    // Clicked on empty area - add waypoint
                    const lastWp = waypoints.length > 0 ? waypoints[waypoints.length - 1] : { svgX: centerX, svgY: startY };
                    const xOffset = Math.round((svgX - lastWp.svgX) / scale);
                    const yOffset = Math.round((svgY - lastWp.svgY) / scale);

                    // Clamp to valid range
                    const clampedX = Math.max(-127, Math.min(127, xOffset));
                    const clampedY = Math.max(-127, Math.min(127, yOffset));

                    console.log('Adding waypoint at:', { svgX, svgY, xOffset: clampedX, yOffset: clampedY });
                    onAddSegment(clampedX, clampedY);
                }
            }
        }

        setDraggingIndex(null);
        setDraggingControlPoint(null);
        setClickStartPos(null);
        setClickStartTime(null);
    };

    // Build path (with bezier curves)
    let pathD = `M ${centerX} ${startY}`;
    let currentX = centerX;
    let currentY = startY;
    for (const seg of segments) {
        const nextX = currentX + seg.xOffset * scale;
        const nextY = currentY + seg.yOffset * scale;

        // Check for bezier control points
        if (seg.controlU !== undefined && seg.controlV !== undefined &&
            (seg.controlU !== 0 || seg.controlV !== 0)) {
            const ctrlX = currentX + (seg.controlU * scale);
            const ctrlY = currentY + (seg.controlV * scale);
            pathD += ` Q ${ctrlX} ${ctrlY} ${nextX} ${nextY}`;
        } else {
            pathD += ` L ${nextX} ${nextY}`;
        }

        currentX = nextX;
        currentY = nextY;
    }

    const isDragging = draggingIndex !== null || draggingControlPoint !== null;

    return (
        <svg
            ref={svgRef}
            width={width}
            height={height}
            style={{
                borderRadius: '6px',
                cursor: isDragging ? 'grabbing' : (hoveredSegment !== null ? 'pointer' : (segments.length < 5 ? 'crosshair' : 'default'))
            }}
            onMouseDown={handleCanvasMouseDown}
            onMouseMove={handleMouseMove}
            onMouseUp={handleMouseUp}
            onMouseLeave={(e) => {
                handleMouseUp(e);
                setHoveredSegment(null);
            }}
        >
            {/* Clickable background - always first for click detection */}
            <rect x="0" y="0" width={width} height={height} fill="#2d5a2d" />

            {/* Background field image */}
            {fieldImageUrl && (
                <image
                    href={fieldImageUrl}
                    x="0"
                    y="0"
                    width={width}
                    height={height}
                    preserveAspectRatio="none"
                    style={{ pointerEvents: 'none' }}
                />
            )}

            {/* LOS */}
            <line x1={0} y1={startY} x2={width} y2={startY}
                stroke="#ffcc00" strokeWidth="2" opacity="0.7" style={{ pointerEvents: 'none' }} />

            {/* Segment hover highlight - show before main path */}
            {hoveredSegment !== null && !isDragging && (
                <line
                    x1={waypoints[hoveredSegment].startX}
                    y1={waypoints[hoveredSegment].startY}
                    x2={waypoints[hoveredSegment].svgX}
                    y2={waypoints[hoveredSegment].svgY}
                    stroke="#ff00ff"
                    strokeWidth="6"
                    strokeLinecap="round"
                    opacity="0.5"
                    style={{ pointerEvents: 'none' }}
                />
            )}

            {/* Route path */}
            <path d={pathD} fill="none" stroke="#00ffff" strokeWidth="3"
                strokeLinecap="round" strokeLinejoin="round" opacity="0.9" style={{ pointerEvents: 'none' }} />

            {/* Waypoint handles and control points */}
            {waypoints.map((wp, idx) => (
                <g key={idx}>
                    {/* Dashed guide line (only for straight segments) */}
                    {!wp.hasControlPoint && (
                        <line x1={wp.startX} y1={wp.startY} x2={wp.svgX} y2={wp.svgY}
                            stroke="#00ffff" strokeWidth="1" strokeDasharray="3,3" opacity="0.5" style={{ pointerEvents: 'none' }} />
                    )}

                    {/* Bezier control point visualization */}
                    {wp.hasControlPoint && wp.ctrlX !== null && wp.ctrlY !== null && (
                        <>
                            {/* Line from start to control point */}
                            <line
                                x1={wp.startX} y1={wp.startY}
                                x2={wp.ctrlX} y2={wp.ctrlY}
                                stroke="#ff00ff" strokeWidth="1.5" strokeDasharray="3,3" opacity="0.7"
                                style={{ pointerEvents: 'none' }}
                            />
                            {/* Line from control point to end */}
                            <line
                                x1={wp.ctrlX} y1={wp.ctrlY}
                                x2={wp.svgX} y2={wp.svgY}
                                stroke="#ff00ff" strokeWidth="1.5" strokeDasharray="3,3" opacity="0.7"
                                style={{ pointerEvents: 'none' }}
                            />
                            {/* Control point handle (diamond) */}
                            <rect
                                x={wp.ctrlX - 6} y={wp.ctrlY - 6}
                                width="12" height="12"
                                fill={draggingControlPoint === idx ? '#ff00ff' : '#ff66ff'}
                                stroke="#fff" strokeWidth="2"
                                transform={`rotate(45, ${wp.ctrlX}, ${wp.ctrlY})`}
                                style={{ cursor: 'grab' }}
                                onMouseDown={(e) => handleControlPointMouseDown(e, idx)}
                            />
                            {/* Control point value tooltip when dragging */}
                            {draggingControlPoint === idx && (
                                <text
                                    x={wp.ctrlX + 15} y={wp.ctrlY - 5}
                                    fill="#ff66ff" fontSize="10" fontFamily="monospace"
                                    style={{ pointerEvents: 'none', textShadow: '1px 1px 2px rgba(0,0,0,0.9)' }}
                                >
                                    ({segments[idx].controlU}, {segments[idx].controlV})
                                </text>
                            )}
                        </>
                    )}

                    {/* Curve indicator badge on waypoint */}
                    {wp.hasControlPoint && (
                        <circle
                            cx={wp.svgX + 8} cy={wp.svgY - 8}
                            r={5}
                            fill="#ff00ff" stroke="#fff" strokeWidth="1"
                            style={{ pointerEvents: 'none' }}
                        />
                    )}

                    {/* Waypoint handle */}
                    <circle
                        cx={wp.svgX} cy={wp.svgY}
                        r={draggingIndex === idx ? 12 : 9}
                        fill={draggingIndex === idx ? '#00ffff' : '#fff'}
                        stroke="#00ffff" strokeWidth="2"
                        style={{ cursor: 'grab' }}
                        onMouseDown={(e) => handleWaypointMouseDown(e, idx)}
                    />
                    <text x={wp.svgX} y={wp.svgY + 4} fill={draggingIndex === idx ? '#000' : '#00ffff'}
                        fontSize="10" fontWeight="bold" textAnchor="middle" style={{ pointerEvents: 'none' }}>
                        {idx + 1}
                    </text>

                    {/* Coordinate tooltip when dragging waypoint */}
                    {draggingIndex === idx && (
                        <text
                            x={wp.svgX + 15} y={wp.svgY - 5}
                            fill="#fff" fontSize="10" fontFamily="monospace"
                            style={{ pointerEvents: 'none', textShadow: '1px 1px 2px rgba(0,0,0,0.9)' }}
                        >
                            ({segments[idx].xOffset}, {segments[idx].yOffset})
                        </text>
                    )}
                </g>
            ))}

            {/* Player start marker */}
            <circle cx={centerX} cy={startY} r={8} fill="#2266cc" stroke="#fff" strokeWidth="2" style={{ pointerEvents: 'none' }} />

            {/* Instructions */}
            <text x={5} y={height - 8} fill="#fff" fontSize="9" opacity="0.8"
                style={{ textShadow: '1px 1px 2px rgba(0,0,0,0.9)', pointerEvents: 'none' }}>
                {isDragging ? 'Release to set position' :
                 hoveredSegment !== null ? 'Click to add curve' :
                 'Drag points | Click line for curve | Drag diamonds'}
            </text>
        </svg>
    );
}

/**
 * RouteCombinedEditor - Unified editor with mini visual diagram + coordinate table
 */
function RouteCombinedEditor({
    slot,
    onApplyRoute,
    onPreviewRoute,
    fieldStyle = 'default'
}) {
    // Initialize from slot's current route points (including curve data)
    const [segments, setSegments] = useState(() => {
        if (slot?.routePoints?.length > 0) {
            return slot.routePoints.map(pt => ({
                xOffset: pt.xOffset || 0,
                yOffset: pt.yOffset || 0,
                command: pt.command || 0x14,
                controlU: pt.controlU || 0,
                controlV: pt.controlV || 0
            }));
        }
        // Default: single short route segment
        return [{ xOffset: 0, yOffset: -10, command: 0x14, controlU: 0, controlV: 0 }];
    });

    // Update preview when segments change
    useEffect(() => {
        if (onPreviewRoute && segments.length > 0) {
            onPreviewRoute({
                id: 'custom',
                name: 'Custom Route',
                points: segments.map(s => ({
                    xOffset: s.xOffset,
                    yOffset: s.yOffset,
                    command: s.command,
                    controlU: s.controlU || 0,
                    controlV: s.controlV || 0
                }))
            });
        }
    }, [segments, onPreviewRoute]);

    const updateSegment = (index, field, value) => {
        const newSegments = [...segments];
        // Clamp values to valid range
        if (field === 'xOffset' || field === 'yOffset' || field === 'controlU' || field === 'controlV') {
            value = Math.max(-127, Math.min(127, parseInt(value) || 0));
        }
        newSegments[index] = { ...newSegments[index], [field]: value };
        setSegments(newSegments);
    };

    // Update both X and Y atomically to avoid race conditions during dragging
    const updateSegmentXY = (index, xOffset, yOffset) => {
        setSegments(prevSegments => {
            const newSegments = [...prevSegments];
            newSegments[index] = {
                ...newSegments[index],
                xOffset: Math.max(-127, Math.min(127, xOffset)),
                yOffset: Math.max(-127, Math.min(127, yOffset))
            };
            return newSegments;
        });
    };

    // Update curve control point (controlU/controlV)
    const updateSegmentCurve = (index, controlU, controlV) => {
        setSegments(prevSegments => {
            const newSegments = [...prevSegments];
            newSegments[index] = {
                ...newSegments[index],
                controlU: Math.max(-127, Math.min(127, controlU)),
                controlV: Math.max(-127, Math.min(127, controlV))
            };
            return newSegments;
        });
    };

    // Toggle curve on/off for a segment
    const toggleSegmentCurve = (index, enabled) => {
        setSegments(prevSegments => {
            const newSegments = [...prevSegments];
            if (enabled) {
                // Add curve at midpoint of segment
                const seg = newSegments[index];
                newSegments[index] = {
                    ...seg,
                    controlU: Math.round(seg.xOffset / 2),
                    controlV: Math.round(seg.yOffset / 2)
                };
            } else {
                // Remove curve
                newSegments[index] = {
                    ...newSegments[index],
                    controlU: 0,
                    controlV: 0
                };
            }
            return newSegments;
        });
    };

    const addSegment = () => {
        if (segments.length < 5) {
            setSegments([...segments, { xOffset: 0, yOffset: -10, command: 0x14, controlU: 0, controlV: 0 }]);
        }
    };

    // Add a segment at specific coordinates (from click on visual editor)
    const addSegmentAt = (xOffset, yOffset) => {
        if (segments.length < 5) {
            setSegments([...segments, { xOffset, yOffset, command: 0x14, controlU: 0, controlV: 0 }]);
        }
    };

    const removeSegment = (index) => {
        if (segments.length > 1) {
            setSegments(segments.filter((_, i) => i !== index));
        }
    };

    const applyChanges = () => {
        if (onApplyRoute) {
            onApplyRoute(slot, {
                id: 'custom',
                name: 'Custom Route',
                points: segments.map(s => ({
                    xOffset: s.xOffset,
                    yOffset: s.yOffset,
                    command: s.command,
                    controlU: s.controlU || 0,
                    controlV: s.controlV || 0
                }))
            });
        }
    };

    return (
        <div style={{ padding: '0.5rem', flex: 1, overflow: 'auto', display: 'flex', flexDirection: 'column' }}>
            {/* Mini visual editor at the top - tall enough to see full routes */}
            <div style={{ marginBottom: '0.75rem' }}>
                <MiniRouteVisualEditor
                    segments={segments}
                    onSegmentChange={updateSegment}
                    onSegmentChangeXY={updateSegmentXY}
                    onSegmentChangeCurve={updateSegmentCurve}
                    onAddSegment={addSegmentAt}
                    width={400}
                    height={340}
                    fieldStyle={fieldStyle}
                />
            </div>

            {/* Coordinate table */}
            <div style={{
                fontSize: '0.7rem',
                color: 'var(--text-muted)',
                marginBottom: '0.375rem'
            }}>
                X: lateral (+ = right), Y: depth (- = upfield). Max 5 segments.
            </div>

            <table style={{
                width: '100%',
                borderCollapse: 'collapse',
                fontSize: '0.75rem',
                marginBottom: '0.5rem'
            }}>
                <thead>
                    <tr style={{ borderBottom: '1px solid var(--glass-border)' }}>
                        <th style={thStyle}>#</th>
                        <th style={thStyle}>X</th>
                        <th style={thStyle}>Y</th>
                        <th style={thStyle}>Curve</th>
                        <th style={thStyle}>CtrlU</th>
                        <th style={thStyle}>CtrlV</th>
                        <th style={thStyle}>Cmd</th>
                        <th style={thStyle}></th>
                    </tr>
                </thead>
                <tbody>
                    {segments.map((seg, idx) => {
                        const hasCurve = seg.controlU !== 0 || seg.controlV !== 0;
                        return (
                            <tr key={idx} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                <td style={tdStyle}>{idx + 1}</td>
                                <td style={tdStyle}>
                                    <input
                                        type="number"
                                        value={seg.xOffset}
                                        onChange={(e) => updateSegment(idx, 'xOffset', e.target.value)}
                                        min={-127}
                                        max={127}
                                        style={inputStyle}
                                    />
                                </td>
                                <td style={tdStyle}>
                                    <input
                                        type="number"
                                        value={seg.yOffset}
                                        onChange={(e) => updateSegment(idx, 'yOffset', e.target.value)}
                                        min={-127}
                                        max={127}
                                        style={inputStyle}
                                    />
                                </td>
                                <td style={tdStyle}>
                                    <input
                                        type="checkbox"
                                        checked={hasCurve}
                                        onChange={(e) => toggleSegmentCurve(idx, e.target.checked)}
                                        style={{ cursor: 'pointer', width: '16px', height: '16px' }}
                                        title={hasCurve ? 'Remove curve' : 'Add curve'}
                                    />
                                </td>
                                <td style={tdStyle}>
                                    {hasCurve ? (
                                        <input
                                            type="number"
                                            value={seg.controlU}
                                            onChange={(e) => updateSegment(idx, 'controlU', e.target.value)}
                                            min={-127}
                                            max={127}
                                            style={{ ...inputStyle, background: '#2d1f3d', borderColor: '#6b3fa0' }}
                                        />
                                    ) : (
                                        <span style={{ color: 'var(--text-muted)', fontSize: '0.65rem' }}>---</span>
                                    )}
                                </td>
                                <td style={tdStyle}>
                                    {hasCurve ? (
                                        <input
                                            type="number"
                                            value={seg.controlV}
                                            onChange={(e) => updateSegment(idx, 'controlV', e.target.value)}
                                            min={-127}
                                            max={127}
                                            style={{ ...inputStyle, background: '#2d1f3d', borderColor: '#6b3fa0' }}
                                        />
                                    ) : (
                                        <span style={{ color: 'var(--text-muted)', fontSize: '0.65rem' }}>---</span>
                                    )}
                                </td>
                                <td style={tdStyle}>
                                    <select
                                        value={seg.command}
                                        onChange={(e) => updateSegment(idx, 'command', parseInt(e.target.value))}
                                        style={selectStyle}
                                    >
                                        {Object.entries(ROUTE_COMMANDS).map(([code, cmd]) => (
                                            <option key={code} value={parseInt(code)}>
                                                {cmd.name}
                                            </option>
                                        ))}
                                    </select>
                                </td>
                                <td style={tdStyle}>
                                    <button
                                        onClick={() => removeSegment(idx)}
                                        disabled={segments.length <= 1}
                                        style={{
                                            ...buttonSmStyle,
                                            color: segments.length <= 1 ? 'var(--text-muted)' : '#ef4444',
                                            cursor: segments.length <= 1 ? 'not-allowed' : 'pointer'
                                        }}
                                        title="Remove segment"
                                    >
                                        x
                                    </button>
                                </td>
                            </tr>
                        );
                    })}
                </tbody>
            </table>

            <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'space-between' }}>
                <button
                    onClick={addSegment}
                    disabled={segments.length >= 5}
                    style={{
                        ...buttonStyle,
                        opacity: segments.length >= 5 ? 0.5 : 1,
                        cursor: segments.length >= 5 ? 'not-allowed' : 'pointer'
                    }}
                >
                    + Add Segment
                </button>
                <button
                    onClick={applyChanges}
                    style={{
                        ...buttonStyle,
                        background: 'var(--accent-color, #4a90d9)',
                        color: '#fff'
                    }}
                >
                    Apply Changes
                </button>
            </div>
        </div>
    );
}

const thStyle = {
    padding: '0.25rem 0.2rem',
    textAlign: 'center',
    fontWeight: '600',
    fontSize: '0.6rem',
    textTransform: 'uppercase',
    color: 'var(--text-muted)'
};

const tdStyle = {
    padding: '0.2rem',
    textAlign: 'center'
};

const inputStyle = {
    width: '42px',
    padding: '0.2rem',
    borderRadius: '3px',
    border: '1px solid var(--glass-border)',
    background: 'var(--background-color)',
    color: 'var(--text-color)',
    fontSize: '0.7rem',
    textAlign: 'center'
};

const selectStyle = {
    padding: '0.25rem',
    borderRadius: '3px',
    border: '1px solid var(--glass-border)',
    background: '#1e1e2e',  // Dark background for visibility
    color: '#e0e0e0',       // Light text color
    fontSize: '0.7rem',
    cursor: 'pointer'
};

const buttonSmStyle = {
    background: 'transparent',
    border: 'none',
    fontSize: '0.8rem',
    fontWeight: 'bold',
    padding: '0.25rem 0.5rem'
};

const buttonStyle = {
    padding: '0.375rem 0.75rem',
    borderRadius: '4px',
    border: '1px solid var(--glass-border)',
    background: 'transparent',
    color: 'var(--text-color)',
    fontSize: '0.75rem',
    cursor: 'pointer'
};

/**
 * RouteSelectorPanel - Inline panel for selecting a route for a player slot
 * Shows in the detail view instead of as a modal
 * Now includes Templates and Coordinates edit modes
 */
export function RouteSelectorPanel({
    slot,
    onSelectRoute,
    onHoverRoute,
    onClose,
    isOffense = true,
    onVisualModeChange = null,  // Callback when visual mode is toggled (no longer used with combined editor)
    fieldStyle = 'default'       // Field background style from parent
}) {
    const [editMode, setEditMode] = useState('templates'); // 'templates' or 'edit' (combined visual+coordinates)

    // Visual mode is no longer a separate mode - it's integrated into the edit tab
    // Keep the callback but it's effectively always false since we use a mini editor
    React.useEffect(() => {
        if (onVisualModeChange) {
            onVisualModeChange(false);  // Combined editor has its own mini visual
        }
    }, [editMode, onVisualModeChange]);
    const [categoryFilter, setCategoryFilter] = useState('all');
    const [positionFilter, setPositionFilter] = useState('all');
    const [searchQuery, setSearchQuery] = useState('');

    // Get position label for the slot
    const slotPosition = EPOS_TO_POSITION[slot?.epos] || 'UNK';

    // Filter routes based on current filters
    const filteredRoutes = useMemo(() => {
        let routes = getFilteredRoutes({
            category: categoryFilter !== 'all' ? categoryFilter : undefined,
            search: searchQuery
        });

        // Filter by position if not "all"
        if (positionFilter !== 'all') {
            const filterDef = POSITION_FILTERS[positionFilter];
            if (filterDef && !filterDef.positions.includes('ALL')) {
                routes = routes.filter(r =>
                    r.validPositions.includes('ALL') ||
                    r.validPositions.some(p => filterDef.positions.includes(p))
                );
            }
        }

        return routes;
    }, [categoryFilter, positionFilter, searchQuery]);

    // Group routes by category for display
    const groupedRoutes = useMemo(() => {
        const groups = {};
        for (const route of filteredRoutes) {
            const cat = route.category;
            if (!groups[cat]) groups[cat] = [];
            groups[cat].push(route);
        }
        return groups;
    }, [filteredRoutes]);

    // Handle route click - apply immediately
    const handleRouteClick = (route) => {
        if (onSelectRoute) {
            onSelectRoute(slot, route);
        }
    };

    // Handle route hover - preview in main diagram
    const handleRouteHover = (route) => {
        if (onHoverRoute) {
            onHoverRoute(route);
        }
    };

    // Handle mouse leave - clear preview
    const handleRouteLeave = () => {
        if (onHoverRoute) {
            onHoverRoute(null);
        }
    };

    if (!slot) return null;

    return (
        <div style={{
            background: 'var(--surface-color, #1e1e2e)',
            borderRadius: '8px',
            border: '1px solid var(--glass-border, #333)',
            display: 'flex',
            flexDirection: 'column',
            height: '100%',
            minHeight: '400px'
        }}>
            {/* Header */}
            <div style={{
                padding: '0.75rem 1rem',
                borderBottom: '1px solid var(--glass-border, #333)',
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center'
            }}>
                <div>
                    <h3 style={{ margin: 0, fontSize: '1rem' }}>
                        Route Editor - Slot {slot.slot} ({slotPosition})
                    </h3>
                </div>
                <button
                    onClick={onClose}
                    style={{
                        background: 'transparent',
                        border: 'none',
                        color: 'var(--text-muted, #888)',
                        fontSize: '1.25rem',
                        cursor: 'pointer',
                        padding: '0.25rem 0.5rem'
                    }}
                >
                    &times;
                </button>
            </div>

            {/* Mode Toggle Tabs - Templates and Edit (combined visual+coordinates) */}
            <div style={{
                display: 'flex',
                borderBottom: '1px solid var(--glass-border, #333)'
            }}>
                <button
                    onClick={() => setEditMode('templates')}
                    style={{
                        flex: 1,
                        padding: '0.5rem',
                        border: 'none',
                        background: editMode === 'templates' ? 'var(--accent-color-dim, rgba(74, 144, 217, 0.1))' : 'transparent',
                        borderBottom: editMode === 'templates' ? '2px solid var(--accent-color, #4a90d9)' : '2px solid transparent',
                        color: editMode === 'templates' ? 'var(--accent-color, #4a90d9)' : 'var(--text-muted)',
                        cursor: 'pointer',
                        fontSize: '0.8rem',
                        fontWeight: '500'
                    }}
                >
                    Templates
                </button>
                <button
                    onClick={() => setEditMode('edit')}
                    style={{
                        flex: 1,
                        padding: '0.5rem',
                        border: 'none',
                        background: editMode === 'edit' ? 'var(--accent-color-dim, rgba(74, 144, 217, 0.1))' : 'transparent',
                        borderBottom: editMode === 'edit' ? '2px solid var(--accent-color, #4a90d9)' : '2px solid transparent',
                        color: editMode === 'edit' ? 'var(--accent-color, #4a90d9)' : 'var(--text-muted)',
                        cursor: 'pointer',
                        fontSize: '0.8rem',
                        fontWeight: '500'
                    }}
                >
                    Edit
                </button>
            </div>

            {/* Edit Mode - Combined Visual + Coordinates */}
            {editMode === 'edit' && (
                <RouteCombinedEditor
                    slot={slot}
                    onApplyRoute={onSelectRoute}
                    onPreviewRoute={onHoverRoute}
                    fieldStyle={fieldStyle}
                />
            )}

            {/* Templates Mode - Filters */}
            {editMode === 'templates' && (
                <>
            {/* Filters */}
            <div style={{
                padding: '0.5rem 1rem',
                borderBottom: '1px solid var(--glass-border, #333)',
                display: 'flex',
                gap: '0.5rem',
                flexWrap: 'wrap',
                alignItems: 'center'
            }}>
                {/* Position Filter */}
                <select
                    value={positionFilter}
                    onChange={(e) => setPositionFilter(e.target.value)}
                    style={{
                        padding: '0.3rem 0.5rem',
                        borderRadius: '4px',
                        border: '1px solid var(--glass-border)',
                        background: 'var(--background-color, #252540)',
                        color: 'var(--text-color, #fff)',
                        fontSize: '0.75rem'
                    }}
                >
                    {Object.entries(POSITION_FILTERS).map(([key, filter]) => (
                        <option key={key} value={key}>{filter.label}</option>
                    ))}
                </select>

                {/* Search */}
                <input
                    type="text"
                    placeholder="Search..."
                    value={searchQuery}
                    onChange={(e) => setSearchQuery(e.target.value)}
                    style={{
                        padding: '0.3rem 0.5rem',
                        borderRadius: '4px',
                        border: '1px solid var(--glass-border)',
                        background: 'var(--background-color, #252540)',
                        color: 'var(--text-color, #fff)',
                        fontSize: '0.75rem',
                        flex: 1,
                        minWidth: '80px'
                    }}
                />
            </div>

            {/* Category Tabs */}
            <div style={{
                padding: '0.5rem',
                borderBottom: '1px solid var(--glass-border, #333)',
                display: 'flex',
                gap: '0.25rem',
                flexWrap: 'wrap'
            }}>
                <button
                    onClick={() => setCategoryFilter('all')}
                    style={{
                        padding: '0.25rem 0.5rem',
                        borderRadius: '4px',
                        border: 'none',
                        background: categoryFilter === 'all' ? 'var(--accent-color, #4a90d9)' : 'transparent',
                        color: 'var(--text-color, #fff)',
                        cursor: 'pointer',
                        fontSize: '0.7rem'
                    }}
                >
                    All
                </button>
                {Object.entries(ROUTE_CATEGORIES).map(([key, label]) => (
                    <button
                        key={key}
                        onClick={() => setCategoryFilter(key)}
                        style={{
                            padding: '0.25rem 0.5rem',
                            borderRadius: '4px',
                            border: 'none',
                            background: categoryFilter === key ? 'var(--accent-color, #4a90d9)' : 'transparent',
                            color: 'var(--text-color, #fff)',
                            cursor: 'pointer',
                            fontSize: '0.7rem',
                            whiteSpace: 'nowrap'
                        }}
                    >
                        {label.replace(' Routes', '').replace(' (Defense)', '')}
                    </button>
                ))}
            </div>

            {/* Route List */}
            <div style={{
                flex: 1,
                overflow: 'auto',
                padding: '0.5rem'
            }}>
                {Object.entries(groupedRoutes).length === 0 ? (
                    <p style={{ color: 'var(--text-muted)', textAlign: 'center', padding: '1rem', fontSize: '0.85rem' }}>
                        No routes match filters
                    </p>
                ) : (
                    Object.entries(groupedRoutes).map(([category, routes]) => (
                        <div key={category} style={{ marginBottom: '1rem' }}>
                            <h4 style={{
                                margin: '0 0 0.5rem',
                                fontSize: '0.75rem',
                                color: 'var(--text-muted)',
                                textTransform: 'uppercase',
                                letterSpacing: '0.05em'
                            }}>
                                {ROUTE_CATEGORIES[category] || category}
                            </h4>
                            <div style={{
                                display: 'grid',
                                gridTemplateColumns: 'repeat(auto-fill, minmax(140px, 1fr))',
                                gap: '0.4rem'
                            }}>
                                {routes.map(route => {
                                    const isUnusual = isUnusualRouteForPosition(route.id, slotPosition);

                                    return (
                                        <div
                                            key={route.id}
                                            onClick={() => handleRouteClick(route)}
                                            onMouseEnter={() => handleRouteHover(route)}
                                            onMouseLeave={handleRouteLeave}
                                            style={{
                                                padding: '0.5rem',
                                                borderRadius: '4px',
                                                border: '1px solid var(--glass-border, #333)',
                                                background: 'var(--background-color, #252540)',
                                                cursor: 'pointer',
                                                transition: 'all 0.1s ease',
                                                display: 'flex',
                                                gap: '0.5rem',
                                                alignItems: 'center'
                                            }}
                                            onMouseOver={(e) => {
                                                e.currentTarget.style.borderColor = 'var(--accent-color, #4a90d9)';
                                                e.currentTarget.style.background = 'var(--accent-color-dim, rgba(74, 144, 217, 0.1))';
                                            }}
                                            onMouseOut={(e) => {
                                                e.currentTarget.style.borderColor = 'var(--glass-border, #333)';
                                                e.currentTarget.style.background = 'var(--background-color, #252540)';
                                            }}
                                        >
                                            <RoutePreview route={route} width={40} height={32} />
                                            <div style={{ flex: 1, minWidth: 0 }}>
                                                <div style={{
                                                    fontWeight: '500',
                                                    fontSize: '0.8rem',
                                                    display: 'flex',
                                                    alignItems: 'center',
                                                    gap: '0.25rem'
                                                }}>
                                                    {route.name}
                                                    {isUnusual && (
                                                        <span style={{
                                                            color: '#eab308',
                                                            fontSize: '0.7rem'
                                                        }} title="Unusual for this position">
                                                            !
                                                        </span>
                                                    )}
                                                </div>
                                            </div>
                                        </div>
                                    );
                                })}
                            </div>
                        </div>
                    ))
                )}
            </div>
                </>
            )}
        </div>
    );
}

// Keep the modal version for backwards compatibility if needed
export function RouteSelector({
    slot,
    isOpen,
    onClose,
    onSelectRoute,
    isOffense = true
}) {
    if (!isOpen) return null;

    return (
        <div style={{
            position: 'fixed',
            top: 0,
            left: 0,
            right: 0,
            bottom: 0,
            backgroundColor: 'rgba(0, 0, 0, 0.7)',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
            zIndex: 1000
        }}>
            <div style={{
                width: '400px',
                maxWidth: '90vw',
                maxHeight: '80vh',
                overflow: 'hidden'
            }}>
                <RouteSelectorPanel
                    slot={slot}
                    onSelectRoute={onSelectRoute}
                    onClose={onClose}
                    isOffense={isOffense}
                />
            </div>
        </div>
    );
}

export default RouteSelector;
