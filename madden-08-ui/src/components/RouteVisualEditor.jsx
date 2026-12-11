import React, { useState, useRef, useCallback, useMemo } from 'react';

/**
 * RouteVisualEditor - Draggable waypoint editor overlay for PlayDiagram
 *
 * Renders interactive waypoint handles that can be dragged to edit routes.
 * Supports bezier curve editing via control points.
 *
 * Controls:
 * - Drag waypoints (white circles) to move them
 * - Double-click to add a new waypoint
 * - Right-click waypoint to delete it
 * - Alt+click waypoint to add/toggle a curve control point
 * - Drag control points (pink diamonds) to adjust curves
 * - Right-click control point to remove the curve
 */
export function RouteVisualEditor({
    slot,
    routePoints,
    onUpdateRoute,
    width = 450,
    height = 320,
    isOffense = true
}) {
    const svgRef = useRef(null);
    const [draggingPoint, setDraggingPoint] = useState(null);
    const [draggingControlPoint, setDraggingControlPoint] = useState(null);
    const [dragOffset, setDragOffset] = useState({ x: 0, y: 0 });
    const [localPoints, setLocalPoints] = useState(null);

    // Use local points during drag, otherwise use props
    const points = localPoints || routePoints || [];

    // Coordinate transformation matching PlayDiagram
    const transform = useMemo(() => {
        const fieldWidth = 180;
        const fieldHeight = 100;
        const scaleX = width / fieldWidth;
        const scaleY = height / fieldHeight;
        const scale = Math.min(scaleX, scaleY);
        const offsetX = (width - fieldWidth * scale) / 2;
        const losPosition = isOffense ? height * 0.65 : height * 0.35;
        const losArty = 68;

        return {
            // Convert artx to SVG X
            x: (artx) => offsetX + (artx * scale),
            // Convert arty to SVG Y
            y: (arty) => {
                const yFromLos = (arty - losArty) * scale;
                return isOffense ? losPosition + yFromLos : losPosition - yFromLos;
            },
            // Route offset scale
            routeScale: scale,
            // Y direction (negative = upfield)
            yDir: isOffense ? 1 : -1,
            // Inverse: SVG coords to route offsets
            svgToOffset: (svgX, svgY, startX, startY) => {
                const xOffset = Math.round((svgX - startX) / scale);
                const yOffset = Math.round((svgY - startY) / scale) * (isOffense ? 1 : -1);
                return {
                    xOffset: Math.max(-127, Math.min(127, xOffset)),
                    yOffset: Math.max(-127, Math.min(127, yOffset))
                };
            },
            // Convert SVG coords to control point offsets (relative to segment start)
            svgToControlOffset: (svgX, svgY, startX, startY) => {
                const controlU = Math.round((svgX - startX) / scale);
                const controlV = Math.round((svgY - startY) / scale) * (isOffense ? 1 : -1);
                return {
                    controlU: Math.max(-127, Math.min(127, controlU)),
                    controlV: Math.max(-127, Math.min(127, controlV))
                };
            }
        };
    }, [width, height, isOffense]);

    // Calculate waypoint positions in SVG coords (including bezier control points)
    const waypoints = useMemo(() => {
        if (!slot || points.length === 0) return [];

        const startX = transform.x(slot.artx);
        const startY = transform.y(slot.arty);

        let currentX = startX;
        let currentY = startY;
        const result = [];

        for (let i = 0; i < points.length; i++) {
            const pt = points[i];
            const dx = pt.xOffset * transform.routeScale;
            const dy = pt.yOffset * transform.routeScale * transform.yDir;
            const nextX = currentX + dx;
            const nextY = currentY + dy;

            // Calculate control point position if present
            let ctrlX = null, ctrlY = null;
            const hasControlPoint = pt.controlU !== undefined && pt.controlV !== undefined &&
                                   (pt.controlU !== 0 || pt.controlV !== 0);
            if (hasControlPoint) {
                ctrlX = currentX + (pt.controlU * transform.routeScale);
                ctrlY = currentY + (pt.controlV * transform.routeScale * transform.yDir);
            }

            result.push({
                index: i,
                svgX: nextX,
                svgY: nextY,
                startX: currentX,
                startY: currentY,
                ctrlX,
                ctrlY,
                hasControlPoint,
                point: pt
            });

            currentX = nextX;
            currentY = nextY;
        }

        return result;
    }, [slot, points, transform]);

    // Commit changes to parent
    const commitChanges = useCallback((newPoints) => {
        if (onUpdateRoute) {
            onUpdateRoute(slot, {
                id: 'visual-edit',
                name: 'Visual Edit',
                points: newPoints.map(p => ({
                    xOffset: p.xOffset,
                    yOffset: p.yOffset,
                    command: p.command || 0x14,
                    controlU: p.controlU || 0,
                    controlV: p.controlV || 0
                }))
            });
        }
    }, [onUpdateRoute, slot]);

    // Handle mouse down on waypoint
    const handleMouseDown = useCallback((e, waypointIndex) => {
        e.preventDefault();
        e.stopPropagation();

        const svg = svgRef.current;
        if (!svg) return;

        // Alt+click to add/toggle control point
        if (e.altKey) {
            const newPoints = [...points];
            const pt = newPoints[waypointIndex];
            const wp = waypoints[waypointIndex];

            if (pt.controlU !== 0 || pt.controlV !== 0) {
                // Remove control point
                newPoints[waypointIndex] = { ...pt, controlU: 0, controlV: 0 };
            } else {
                // Add control point at midpoint of segment
                const midU = Math.round(pt.xOffset / 2);
                const midV = Math.round(pt.yOffset / 2);
                newPoints[waypointIndex] = { ...pt, controlU: midU, controlV: midV };
            }
            commitChanges(newPoints);
            return;
        }

        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left;
        const svgY = e.clientY - rect.top;
        const wp = waypoints[waypointIndex];

        setDraggingPoint(waypointIndex);
        setDraggingControlPoint(null);
        setDragOffset({ x: svgX - wp.svgX, y: svgY - wp.svgY });
        setLocalPoints([...points]);
    }, [waypoints, points, commitChanges]);

    // Handle mouse down on control point
    const handleControlPointMouseDown = useCallback((e, waypointIndex) => {
        e.preventDefault();
        e.stopPropagation();

        const svg = svgRef.current;
        if (!svg) return;

        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left;
        const svgY = e.clientY - rect.top;
        const wp = waypoints[waypointIndex];

        setDraggingControlPoint(waypointIndex);
        setDraggingPoint(null);
        setDragOffset({ x: svgX - wp.ctrlX, y: svgY - wp.ctrlY });
        setLocalPoints([...points]);
    }, [waypoints, points]);

    // Handle right-click on control point to remove it
    const handleControlPointContextMenu = useCallback((e, waypointIndex) => {
        e.preventDefault();
        e.stopPropagation();

        const newPoints = [...points];
        newPoints[waypointIndex] = {
            ...newPoints[waypointIndex],
            controlU: 0,
            controlV: 0
        };
        commitChanges(newPoints);
    }, [points, commitChanges]);

    // Handle mouse move
    const handleMouseMove = useCallback((e) => {
        const svg = svgRef.current;
        if (!svg || !localPoints) return;

        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left - dragOffset.x;
        const svgY = e.clientY - rect.top - dragOffset.y;

        if (draggingPoint !== null) {
            // Dragging a waypoint
            const wp = waypoints[draggingPoint];
            if (!wp) return;

            const { xOffset, yOffset } = transform.svgToOffset(svgX, svgY, wp.startX, wp.startY);

            const newPoints = [...localPoints];
            newPoints[draggingPoint] = {
                ...newPoints[draggingPoint],
                xOffset,
                yOffset
            };
            setLocalPoints(newPoints);
        } else if (draggingControlPoint !== null) {
            // Dragging a control point
            const wp = waypoints[draggingControlPoint];
            if (!wp) return;

            const { controlU, controlV } = transform.svgToControlOffset(svgX, svgY, wp.startX, wp.startY);

            const newPoints = [...localPoints];
            newPoints[draggingControlPoint] = {
                ...newPoints[draggingControlPoint],
                controlU,
                controlV
            };
            setLocalPoints(newPoints);
        }
    }, [draggingPoint, draggingControlPoint, localPoints, dragOffset, waypoints, transform]);

    // Handle mouse up
    const handleMouseUp = useCallback(() => {
        if ((draggingPoint !== null || draggingControlPoint !== null) && localPoints) {
            commitChanges(localPoints);
        }
        setDraggingPoint(null);
        setDraggingControlPoint(null);
        setDragOffset({ x: 0, y: 0 });
        setLocalPoints(null);
    }, [draggingPoint, draggingControlPoint, localPoints, commitChanges]);

    // Add waypoint at click position
    const handleAddPoint = useCallback((e) => {
        if (draggingPoint !== null || draggingControlPoint !== null) return;

        const svg = svgRef.current;
        if (!svg) return;

        const rect = svg.getBoundingClientRect();
        const svgX = e.clientX - rect.left;
        const svgY = e.clientY - rect.top;

        // Find closest segment to add point after
        let bestIndex = points.length - 1;
        let bestDist = Infinity;

        for (let i = 0; i < waypoints.length; i++) {
            const wp = waypoints[i];
            const dist = Math.sqrt(Math.pow(wp.svgX - svgX, 2) + Math.pow(wp.svgY - svgY, 2));
            if (dist < bestDist) {
                bestDist = dist;
                bestIndex = i;
            }
        }

        // Get the start position (end of previous segment or player start)
        const startWp = waypoints[bestIndex];
        if (!startWp) return;

        const { xOffset, yOffset } = transform.svgToOffset(svgX, svgY, startWp.startX, startWp.startY);

        // Insert new point after the closest one
        const newPoints = [...points];
        newPoints.splice(bestIndex + 1, 0, {
            xOffset: Math.round(xOffset * 0.5), // Midpoint
            yOffset: Math.round(yOffset * 0.5),
            command: 0x14,
            controlU: 0,
            controlV: 0
        });

        if (newPoints.length <= 5) {
            commitChanges(newPoints);
        }
    }, [draggingPoint, draggingControlPoint, points, waypoints, transform, commitChanges]);

    // Delete waypoint on right-click
    const handleContextMenu = useCallback((e, waypointIndex) => {
        e.preventDefault();
        e.stopPropagation();

        if (points.length <= 1) return; // Keep at least one point

        const newPoints = points.filter((_, i) => i !== waypointIndex);
        commitChanges(newPoints);
    }, [points, commitChanges]);

    // Calculate start position (safe even with no slot - will be 0,0)
    const startX = slot ? transform.x(slot.artx) : 0;
    const startY = slot ? transform.y(slot.arty) : 0;

    // Recalculate waypoints for display when dragging (including control points)
    const displayWaypoints = useMemo(() => {
        if (!localPoints) return waypoints;

        let currX = startX;
        let currY = startY;
        return localPoints.map((pt, i) => {
            const dx = pt.xOffset * transform.routeScale;
            const dy = pt.yOffset * transform.routeScale * transform.yDir;
            const nextX = currX + dx;
            const nextY = currY + dy;

            // Calculate control point position if present
            let ctrlX = null, ctrlY = null;
            const hasControlPoint = pt.controlU !== undefined && pt.controlV !== undefined &&
                                   (pt.controlU !== 0 || pt.controlV !== 0);
            if (hasControlPoint) {
                ctrlX = currX + (pt.controlU * transform.routeScale);
                ctrlY = currY + (pt.controlV * transform.routeScale * transform.yDir);
            }

            const result = {
                index: i,
                svgX: nextX,
                svgY: nextY,
                startX: currX,
                startY: currY,
                ctrlX,
                ctrlY,
                hasControlPoint,
                point: pt
            };
            currX = nextX;
            currY = nextY;
            return result;
        });
    }, [localPoints, waypoints, startX, startY, transform]);

    // Early return after all hooks
    if (!slot || points.length === 0) return null;

    // Generate route path for preview (matching PlayDiagram's bezier logic)
    let pathD = `M ${startX} ${startY}`;
    let currentX = startX;
    let currentY = startY;

    // Use local points if dragging
    const displayPoints = localPoints || points;
    for (const pt of displayPoints) {
        const dx = pt.xOffset * transform.routeScale;
        const dy = pt.yOffset * transform.routeScale * transform.yDir;
        const nextX = currentX + dx;
        const nextY = currentY + dy;

        // Check for bezier control points (controlU/controlV)
        if (pt.controlU !== undefined && pt.controlV !== undefined &&
            (pt.controlU !== 0 || pt.controlV !== 0)) {
            // Quadratic bezier with control point
            const ctrlX = currentX + (pt.controlU * transform.routeScale);
            const ctrlY = currentY + (pt.controlV * transform.routeScale * transform.yDir);
            pathD += ` Q ${ctrlX} ${ctrlY} ${nextX} ${nextY}`;
        } else {
            // Simple line segment
            pathD += ` L ${nextX} ${nextY}`;
        }

        currentX = nextX;
        currentY = nextY;
    }

    const isDragging = draggingPoint !== null || draggingControlPoint !== null;

    return (
        <svg
            ref={svgRef}
            width={width}
            height={height}
            style={{
                position: 'absolute',
                top: 0,
                left: 0,
                cursor: isDragging ? 'grabbing' : 'crosshair',
                pointerEvents: 'all'
            }}
            onMouseMove={handleMouseMove}
            onMouseUp={handleMouseUp}
            onMouseLeave={handleMouseUp}
            onDoubleClick={handleAddPoint}
        >
            {/* Route path preview (editing version in cyan) */}
            <path
                d={pathD}
                fill="none"
                stroke="#00ffff"
                strokeWidth="3"
                strokeLinecap="round"
                strokeLinejoin="round"
                opacity="0.8"
                pointerEvents="none"
            />

            {/* Waypoint handles */}
            {displayWaypoints.map((wp, idx) => (
                <g key={idx}>
                    {/* Connection line to previous point (dashed guide) */}
                    <line
                        x1={wp.startX}
                        y1={wp.startY}
                        x2={wp.svgX}
                        y2={wp.svgY}
                        stroke="#00ffff"
                        strokeWidth="1"
                        strokeDasharray="4,4"
                        opacity="0.4"
                        pointerEvents="none"
                    />

                    {/* Bezier control point visualization and handle */}
                    {wp.hasControlPoint && wp.ctrlX !== null && wp.ctrlY !== null && (
                        <>
                            {/* Line from start to control point */}
                            <line
                                x1={wp.startX}
                                y1={wp.startY}
                                x2={wp.ctrlX}
                                y2={wp.ctrlY}
                                stroke="#ff00ff"
                                strokeWidth="1.5"
                                strokeDasharray="3,3"
                                opacity="0.7"
                                pointerEvents="none"
                            />
                            {/* Line from control point to end */}
                            <line
                                x1={wp.ctrlX}
                                y1={wp.ctrlY}
                                x2={wp.svgX}
                                y2={wp.svgY}
                                stroke="#ff00ff"
                                strokeWidth="1.5"
                                strokeDasharray="3,3"
                                opacity="0.7"
                                pointerEvents="none"
                            />
                            {/* Control point handle (diamond shape) - DRAGGABLE */}
                            <rect
                                x={wp.ctrlX - 6}
                                y={wp.ctrlY - 6}
                                width="12"
                                height="12"
                                fill={draggingControlPoint === idx ? '#ff00ff' : '#ff66ff'}
                                stroke="#fff"
                                strokeWidth="2"
                                transform={`rotate(45, ${wp.ctrlX}, ${wp.ctrlY})`}
                                style={{ cursor: 'grab' }}
                                onMouseDown={(e) => handleControlPointMouseDown(e, idx)}
                                onContextMenu={(e) => handleControlPointContextMenu(e, idx)}
                            />
                            {/* Control point label */}
                            <text
                                x={wp.ctrlX}
                                y={wp.ctrlY - 10}
                                fill="#ff66ff"
                                fontSize="8"
                                textAnchor="middle"
                                pointerEvents="none"
                            >
                                curve
                            </text>
                        </>
                    )}

                    {/* Waypoint handle */}
                    <circle
                        cx={wp.svgX}
                        cy={wp.svgY}
                        r={draggingPoint === idx ? 10 : 8}
                        fill={draggingPoint === idx ? '#00ffff' : '#fff'}
                        stroke="#00ffff"
                        strokeWidth="2"
                        style={{ cursor: 'grab' }}
                        onMouseDown={(e) => handleMouseDown(e, idx)}
                        onContextMenu={(e) => handleContextMenu(e, idx)}
                    />

                    {/* Segment number label */}
                    <text
                        x={wp.svgX}
                        y={wp.svgY + 4}
                        fill={draggingPoint === idx ? '#000' : '#00ffff'}
                        fontSize="10"
                        fontWeight="bold"
                        textAnchor="middle"
                        pointerEvents="none"
                    >
                        {idx + 1}
                    </text>

                    {/* Coordinate tooltip when dragging waypoint */}
                    {draggingPoint === idx && (
                        <text
                            x={wp.svgX + 15}
                            y={wp.svgY - 5}
                            fill="#fff"
                            fontSize="10"
                            fontFamily="monospace"
                            pointerEvents="none"
                        >
                            ({wp.point.xOffset}, {wp.point.yOffset})
                        </text>
                    )}

                    {/* Coordinate tooltip when dragging control point */}
                    {draggingControlPoint === idx && wp.hasControlPoint && (
                        <text
                            x={wp.ctrlX + 15}
                            y={wp.ctrlY - 5}
                            fill="#ff66ff"
                            fontSize="10"
                            fontFamily="monospace"
                            pointerEvents="none"
                        >
                            curve: ({wp.point.controlU}, {wp.point.controlV})
                        </text>
                    )}
                </g>
            ))}

            {/* Player start position marker */}
            <circle
                cx={startX}
                cy={startY}
                r={6}
                fill="#00ff00"
                stroke="#fff"
                strokeWidth="2"
                pointerEvents="none"
            />

            {/* Instructions overlay */}
            <text
                x={width / 2}
                y={height - 8}
                fill="#fff"
                fontSize="9"
                textAnchor="middle"
                opacity="0.6"
                pointerEvents="none"
            >
                Drag points | Double-click to add | Right-click to delete | Alt+click point to add curve | Drag pink diamond to shape curve
            </text>
        </svg>
    );
}

export default RouteVisualEditor;
