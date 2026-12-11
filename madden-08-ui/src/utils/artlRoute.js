// ARTL stores route points as positions measured from the player's start.
// The editor works in relative steps (each point measured from the previous one),
// so convert when reading. The server converts back (RouteStepBuilder.ToAbsolute) when saving.
// Evidence: docs/analysis/formation-position-loading.md and the 2026-12-11 route/formation design.

const MAX_POINTS = 10; // UpdateRoutes writes at most 10 ARTL nodes

const field = (artl, name, suffix) =>
    artl[`${name}${suffix}`] ?? artl[`${name.toUpperCase()}${suffix}`] ?? 0;

export function artlToRelativePoints(artl) {
    const points = [];
    const segmentCount = artl.acnt || artl.ACNT || 5;
    let prevX = 0;
    let prevY = 0;

    for (let i = 1; i <= Math.min(segmentCount, MAX_POINTS); i++) {
        const suffix = String(i).padStart(2, '0');
        const x = field(artl, 'ax', suffix);
        const y = field(artl, 'ay', suffix);
        const sp = field(artl, 'sp', suffix);
        const ct = field(artl, 'ct', suffix);
        const au = field(artl, 'au', suffix);
        const av = field(artl, 'av', suffix);
        const at = field(artl, 'at', suffix);
        const dx = x - prevX;
        const dy = y - prevY;
        prevX = x;
        prevY = y;

        // Only include segments that have some data
        // sp=0 with movement is still valid (blocking/stationary routes)
        if (sp !== 0 || dx !== 0 || dy !== 0 || au !== 0 || av !== 0) {
            points.push({
                xOffset: dx,
                yOffset: dy,
                command: sp,
                controlType: ct,   // 0=line, 1=curve start, 2=end point
                controlU: au,      // Bezier control X offset
                controlV: av,      // Bezier control Y offset
                artType: at,
                isTerminator: ct === 2 || i === segmentCount
            });
        }
    }

    return points;
}
