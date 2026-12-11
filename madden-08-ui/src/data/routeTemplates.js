/**
 * Route Templates for Madden 08 Playbook Editor
 *
 * Each template contains:
 * - name: Display name for the route
 * - category: Route category for filtering
 * - validPositions: Array of positions that can run this route, or ["ALL"]
 * - points: Array of route points with ARTL-compatible data
 *
 * Route point structure:
 * - xOffset: X offset from player start (positive = right, negative = left)
 * - yOffset: Y offset from player start (negative = upfield, positive = backfield)
 * - command: Route command byte (0x13=move, 0x14=run, 0x2F=block, etc.)
 * - controlU: Bezier control point X (0 for straight lines)
 * - controlV: Bezier control point Y (0 for straight lines)
 *
 * Command codes (from reverse engineering):
 * 0x03 = Block
 * 0x13 = Standard movement
 * 0x14 = Running/pattern point
 * 0x1E = Hold position
 * 0x1F = Zone offset (defensive)
 * 0x21 = Zone target (defensive)
 * 0x25 = Blocking point
 * 0x26 = Direction point
 * 0x2F = Blocking assignment
 * 0x33 = Motion modifier
 * 0x34 = Lead block modifier
 * 0x47 = Special
 * 0x54 = End marker
 */

// Route categories for filtering
export const ROUTE_CATEGORIES = {
    receiver: 'Receiver Routes',
    flat: 'Flat & Screen Routes',
    blocking: 'Blocking Routes',
    rb: 'Running Back Routes',
    zone: 'Zone Coverage (Defense)',
    special: 'Special Routes'
};

// Position groups for filtering
export const POSITION_FILTERS = {
    all: { label: 'All Positions', positions: ['ALL'] },
    receivers: { label: 'Receivers (WR/TE)', positions: ['WR', 'TE'] },
    backs: { label: 'Running Backs (HB/FB)', positions: ['HB', 'FB'] },
    oline: { label: 'Offensive Line', positions: ['LT', 'LG', 'C', 'RG', 'RT'] },
    qb: { label: 'Quarterback', positions: ['QB'] },
    dbacks: { label: 'Defensive Backs', positions: ['CB', 'FS', 'SS'] },
    linebackers: { label: 'Linebackers', positions: ['LOLB', 'MLB', 'ROLB'] }
};

// Complete route template catalog
export const ROUTE_TEMPLATES = {
    // ========== RECEIVER ROUTES ==========
    streak: {
        id: 'streak',
        name: 'Streak',
        category: 'receiver',
        description: 'Vertical deep route straight upfield',
        validPositions: ['WR', 'TE', 'HB', 'FB'],
        points: [
            { xOffset: 0, yOffset: -40, command: 0x14, controlU: 0, controlV: 0 }
        ]
    },
    slant: {
        id: 'slant',
        name: 'Slant',
        category: 'receiver',
        description: 'Quick diagonal route inside',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 15, yOffset: -15, command: 0x14, controlU: 5, controlV: -5 }
        ]
    },
    slantLeft: {
        id: 'slantLeft',
        name: 'Slant (Left)',
        category: 'receiver',
        description: 'Quick diagonal route to the left',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: -15, yOffset: -15, command: 0x14, controlU: -5, controlV: -5 }
        ]
    },
    out: {
        id: 'out',
        name: 'Out',
        category: 'receiver',
        description: 'Route to the sideline',
        validPositions: ['WR', 'TE', 'HB'],
        points: [
            { xOffset: 0, yOffset: -10, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 20, yOffset: 0, command: 0x14, controlU: 5, controlV: -2 }
        ]
    },
    outLeft: {
        id: 'outLeft',
        name: 'Out (Left)',
        category: 'receiver',
        description: 'Route to the left sideline',
        validPositions: ['WR', 'TE', 'HB'],
        points: [
            { xOffset: 0, yOffset: -10, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: -20, yOffset: 0, command: 0x14, controlU: -5, controlV: -2 }
        ]
    },
    quickOut: {
        id: 'quickOut',
        name: 'Quick Out',
        category: 'receiver',
        description: 'Short out route',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -5, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 12, yOffset: 0, command: 0x14, controlU: 3, controlV: 0 }
        ]
    },
    deepOut: {
        id: 'deepOut',
        name: 'Deep Out',
        category: 'receiver',
        description: 'Long out route (15+ yards)',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -18, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 20, yOffset: 0, command: 0x14, controlU: 5, controlV: -3 }
        ]
    },
    in: {
        id: 'in',
        name: 'In (Dig)',
        category: 'receiver',
        description: 'Route breaking inside across the field',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -12, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: -18, yOffset: 0, command: 0x14, controlU: -4, controlV: -2 }
        ]
    },
    hitch: {
        id: 'hitch',
        name: 'Hitch',
        category: 'receiver',
        description: 'Short hook route',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -8, command: 0x14, controlU: 0, controlV: 0 }
        ]
    },
    curl: {
        id: 'curl',
        name: 'Curl',
        category: 'receiver',
        description: 'Medium hook route with turn back',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -15, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 2, yOffset: 3, command: 0x14, controlU: 0, controlV: 2 }
        ]
    },
    comeback: {
        id: 'comeback',
        name: 'Comeback',
        category: 'receiver',
        description: 'Deep comeback route toward sideline',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -20, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 8, yOffset: 5, command: 0x14, controlU: 3, controlV: 3 }
        ]
    },
    corner: {
        id: 'corner',
        name: 'Corner',
        category: 'receiver',
        description: 'Diagonal route toward corner of end zone',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -10, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 20, yOffset: -25, command: 0x14, controlU: 8, controlV: -10 }
        ]
    },
    post: {
        id: 'post',
        name: 'Post',
        category: 'receiver',
        description: 'Diagonal route toward middle of field',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -10, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: -15, yOffset: -25, command: 0x14, controlU: -6, controlV: -10 }
        ]
    },
    wheel: {
        id: 'wheel',
        name: 'Wheel',
        category: 'receiver',
        description: 'Arc route up the sideline',
        validPositions: ['WR', 'HB', 'FB', 'TE'],
        points: [
            { xOffset: -8, yOffset: 0, command: 0x13, controlU: -4, controlV: 2 },
            { xOffset: 0, yOffset: -8, command: 0x13, controlU: 4, controlV: -4 },
            { xOffset: 10, yOffset: -25, command: 0x14, controlU: 3, controlV: -10 }
        ]
    },
    outAndUp: {
        id: 'outAndUp',
        name: 'Out-n-Up',
        category: 'receiver',
        description: 'Double move: out fake then vertical',
        validPositions: ['WR', 'TE'],
        points: [
            { xOffset: 0, yOffset: -8, command: 0x13, controlU: 0, controlV: 0 },
            { xOffset: 8, yOffset: 0, command: 0x13, controlU: 3, controlV: 0 },
            { xOffset: 5, yOffset: -30, command: 0x14, controlU: 0, controlV: -10 }
        ]
    },

    // ========== FLAT & SCREEN ROUTES ==========
    flatRight: {
        id: 'flatRight',
        name: 'Flats Rt',
        category: 'flat',
        description: 'Flat route to the right',
        validPositions: ['HB', 'FB', 'TE', 'WR'],
        points: [
            { xOffset: 15, yOffset: -3, command: 0x14, controlU: 5, controlV: 0 }
        ]
    },
    flatLeft: {
        id: 'flatLeft',
        name: 'Flats Lt',
        category: 'flat',
        description: 'Flat route to the left',
        validPositions: ['HB', 'FB', 'TE', 'WR'],
        points: [
            { xOffset: -15, yOffset: -3, command: 0x14, controlU: -5, controlV: 0 }
        ]
    },
    flatRightCutUp: {
        id: 'flatRightCutUp',
        name: 'Flats Rt Cut Up',
        category: 'flat',
        description: 'Flat right then cut upfield',
        validPositions: ['HB', 'FB', 'TE'],
        points: [
            { xOffset: 12, yOffset: -2, command: 0x13, controlU: 4, controlV: 0 },
            { xOffset: 5, yOffset: -15, command: 0x14, controlU: 0, controlV: -5 }
        ]
    },
    flatLeftCutUp: {
        id: 'flatLeftCutUp',
        name: 'Flats Lt Cut Up',
        category: 'flat',
        description: 'Flat left then cut upfield',
        validPositions: ['HB', 'FB', 'TE'],
        points: [
            { xOffset: -12, yOffset: -2, command: 0x13, controlU: -4, controlV: 0 },
            { xOffset: -5, yOffset: -15, command: 0x14, controlU: 0, controlV: -5 }
        ]
    },
    swingRight: {
        id: 'swingRight',
        name: 'Swing Rt',
        category: 'flat',
        description: 'Swing route to the right',
        validPositions: ['HB', 'FB'],
        points: [
            { xOffset: 5, yOffset: 3, command: 0x13, controlU: 2, controlV: 2 },
            { xOffset: 18, yOffset: -5, command: 0x14, controlU: 6, controlV: -3 }
        ]
    },
    swingLeft: {
        id: 'swingLeft',
        name: 'Swing Lt',
        category: 'flat',
        description: 'Swing route to the left',
        validPositions: ['HB', 'FB'],
        points: [
            { xOffset: -5, yOffset: 3, command: 0x13, controlU: -2, controlV: 2 },
            { xOffset: -18, yOffset: -5, command: 0x14, controlU: -6, controlV: -3 }
        ]
    },
    screenRight: {
        id: 'screenRight',
        name: 'Screen Rt',
        category: 'flat',
        description: 'Screen pass to the right',
        validPositions: ['HB', 'FB', 'WR'],
        points: [
            { xOffset: 3, yOffset: 5, command: 0x13, controlU: 0, controlV: 2 },
            { xOffset: 15, yOffset: 2, command: 0x14, controlU: 5, controlV: 0 }
        ]
    },
    screenLeft: {
        id: 'screenLeft',
        name: 'Screen Lt',
        category: 'flat',
        description: 'Screen pass to the left',
        validPositions: ['HB', 'FB', 'WR'],
        points: [
            { xOffset: -3, yOffset: 5, command: 0x13, controlU: 0, controlV: 2 },
            { xOffset: -15, yOffset: 2, command: 0x14, controlU: -5, controlV: 0 }
        ]
    },

    // ========== BLOCKING ROUTES ==========
    block: {
        id: 'block',
        name: 'Block',
        category: 'blocking',
        description: 'Standard pass blocking',
        validPositions: ['ALL'],
        points: [
            { xOffset: 0, yOffset: -2, command: 0x2F, controlU: 0, controlV: 0 }
        ]
    },
    passBlock: {
        id: 'passBlock',
        name: 'Pass Block',
        category: 'blocking',
        description: 'Pass protection assignment',
        validPositions: ['ALL'],
        points: [
            { xOffset: 0, yOffset: 2, command: 0x25, controlU: 0, controlV: 0 }
        ]
    },
    runBlock: {
        id: 'runBlock',
        name: 'Run Block',
        category: 'blocking',
        description: 'Run blocking assignment',
        validPositions: ['ALL'],
        points: [
            { xOffset: 0, yOffset: -3, command: 0x25, controlU: 0, controlV: 0 }
        ]
    },
    leadRight: {
        id: 'leadRight',
        name: 'Lead Rt',
        category: 'blocking',
        description: 'Lead block to the right',
        validPositions: ['FB', 'HB', 'TE'],
        points: [
            { xOffset: 8, yOffset: -5, command: 0x34, controlU: 3, controlV: -2 }
        ]
    },
    leadLeft: {
        id: 'leadLeft',
        name: 'Lead Lt',
        category: 'blocking',
        description: 'Lead block to the left',
        validPositions: ['FB', 'HB', 'TE'],
        points: [
            { xOffset: -8, yOffset: -5, command: 0x34, controlU: -3, controlV: -2 }
        ]
    },
    leadInsideRight: {
        id: 'leadInsideRight',
        name: 'Lead Inside Rt',
        category: 'blocking',
        description: 'Inside lead block to the right',
        validPositions: ['FB', 'HB'],
        points: [
            { xOffset: 5, yOffset: -8, command: 0x34, controlU: 2, controlV: -3 }
        ]
    },
    leadInsideLeft: {
        id: 'leadInsideLeft',
        name: 'Lead Inside Lt',
        category: 'blocking',
        description: 'Inside lead block to the left',
        validPositions: ['FB', 'HB'],
        points: [
            { xOffset: -5, yOffset: -8, command: 0x34, controlU: -2, controlV: -3 }
        ]
    },
    leadOutsideRight: {
        id: 'leadOutsideRight',
        name: 'Lead Outside Rt',
        category: 'blocking',
        description: 'Outside lead block to the right',
        validPositions: ['FB', 'HB', 'TE'],
        points: [
            { xOffset: 12, yOffset: -3, command: 0x34, controlU: 4, controlV: -1 }
        ]
    },
    leadOutsideLeft: {
        id: 'leadOutsideLeft',
        name: 'Lead Outside Lt',
        category: 'blocking',
        description: 'Outside lead block to the left',
        validPositions: ['FB', 'HB', 'TE'],
        points: [
            { xOffset: -12, yOffset: -3, command: 0x34, controlU: -4, controlV: -1 }
        ]
    },
    diveRight: {
        id: 'diveRight',
        name: 'Dive Rt',
        category: 'blocking',
        description: 'Dive block to the right',
        validPositions: ['FB', 'HB'],
        points: [
            { xOffset: 3, yOffset: -10, command: 0x34, controlU: 1, controlV: -4 }
        ]
    },
    diveLeft: {
        id: 'diveLeft',
        name: 'Dive Lt',
        category: 'blocking',
        description: 'Dive block to the left',
        validPositions: ['FB', 'HB'],
        points: [
            { xOffset: -3, yOffset: -10, command: 0x34, controlU: -1, controlV: -4 }
        ]
    },

    // ========== RUNNING BACK ROUTES ==========
    receivePitch: {
        id: 'receivePitch',
        name: 'Receive Pitch',
        category: 'rb',
        description: 'Position to receive pitch',
        validPositions: ['HB', 'FB'],
        points: [
            { xOffset: -10, yOffset: 2, command: 0x14, controlU: -3, controlV: 1 }
        ]
    },
    draw: {
        id: 'draw',
        name: 'Draw',
        category: 'rb',
        description: 'Draw play route (delay)',
        validPositions: ['HB', 'FB'],
        points: [
            { xOffset: 0, yOffset: 3, command: 0x13, controlU: 0, controlV: 1 },
            { xOffset: 0, yOffset: -8, command: 0x14, controlU: 0, controlV: -3 }
        ]
    },
    delayRight: {
        id: 'delayRight',
        name: 'Delay Rt',
        category: 'rb',
        description: 'Delay route to the right',
        validPositions: ['HB', 'FB', 'TE'],
        points: [
            { xOffset: 2, yOffset: 2, command: 0x13, controlU: 0, controlV: 1 },
            { xOffset: 12, yOffset: -10, command: 0x14, controlU: 4, controlV: -4 }
        ]
    },
    delayLeft: {
        id: 'delayLeft',
        name: 'Delay Lt',
        category: 'rb',
        description: 'Delay route to the left',
        validPositions: ['HB', 'FB', 'TE'],
        points: [
            { xOffset: -2, yOffset: 2, command: 0x13, controlU: 0, controlV: 1 },
            { xOffset: -12, yOffset: -10, command: 0x14, controlU: -4, controlV: -4 }
        ]
    },
    checkRelease: {
        id: 'checkRelease',
        name: 'Check & Release',
        category: 'rb',
        description: 'Block check then release into route',
        validPositions: ['HB', 'FB'],
        points: [
            { xOffset: 0, yOffset: 0, command: 0x25, controlU: 0, controlV: 0 },
            { xOffset: 8, yOffset: -8, command: 0x14, controlU: 3, controlV: -3 }
        ]
    },

    // ========== ZONE COVERAGE (DEFENSE) ==========
    hookZone: {
        id: 'hookZone',
        name: 'Hook Zone',
        category: 'zone',
        description: 'Short middle zone coverage',
        validPositions: ['MLB', 'LOLB', 'ROLB', 'SS', 'FS'],
        points: [
            { xOffset: 0, yOffset: 8, command: 0x21, controlU: 0, controlV: 3 }
        ]
    },
    curlFlatZone: {
        id: 'curlFlatZone',
        name: 'Curl Flat Zone',
        category: 'zone',
        description: 'Curl-flat combination coverage',
        validPositions: ['CB', 'LOLB', 'ROLB', 'SS'],
        points: [
            { xOffset: 10, yOffset: 5, command: 0x21, controlU: 4, controlV: 2 }
        ]
    },
    flatZone: {
        id: 'flatZone',
        name: 'Flat Zone',
        category: 'zone',
        description: 'Sideline flat coverage',
        validPositions: ['CB', 'LOLB', 'ROLB', 'SS', 'FS'],
        points: [
            { xOffset: 15, yOffset: 3, command: 0x21, controlU: 5, controlV: 1 }
        ]
    },
    deepZone: {
        id: 'deepZone',
        name: 'Deep Zone',
        category: 'zone',
        description: 'Deep coverage responsibility',
        validPositions: ['CB', 'FS', 'SS'],
        points: [
            { xOffset: 0, yOffset: 20, command: 0x21, controlU: 0, controlV: 8 }
        ]
    },
    deepThird: {
        id: 'deepThird',
        name: 'Deep Third',
        category: 'zone',
        description: 'Deep third zone coverage',
        validPositions: ['CB', 'FS', 'SS'],
        points: [
            { xOffset: 8, yOffset: 25, command: 0x21, controlU: 3, controlV: 10 }
        ]
    },
    qbSpy: {
        id: 'qbSpy',
        name: 'QB Spy',
        category: 'zone',
        description: 'Quarterback spy assignment',
        validPositions: ['MLB', 'LOLB', 'ROLB', 'DT', 'DE'],
        points: [
            { xOffset: 0, yOffset: 2, command: 0x47, controlU: 0, controlV: 0 }
        ]
    },

    // ========== SPECIAL ROUTES ==========
    hold: {
        id: 'hold',
        name: 'Hold',
        category: 'special',
        description: 'Hold position / stationary',
        validPositions: ['ALL'],
        points: [
            { xOffset: 0, yOffset: 0, command: 0x1E, controlU: 0, controlV: 0 }
        ]
    },
    motion: {
        id: 'motion',
        name: 'Motion',
        category: 'special',
        description: 'Pre-snap motion',
        validPositions: ['WR', 'TE', 'HB', 'FB'],
        points: [
            { xOffset: 20, yOffset: 0, command: 0x33, controlU: 5, controlV: 0 }
        ]
    },
    customRoute: {
        id: 'customRoute',
        name: 'Custom Route',
        category: 'special',
        description: 'User-defined custom route',
        validPositions: ['ALL'],
        points: [
            { xOffset: 0, yOffset: -10, command: 0x14, controlU: 0, controlV: 0 }
        ]
    }
};

// Get routes by category
export function getRoutesByCategory(category) {
    return Object.values(ROUTE_TEMPLATES).filter(r => r.category === category);
}

// Get routes valid for a specific position
export function getRoutesForPosition(position) {
    return Object.values(ROUTE_TEMPLATES).filter(r =>
        r.validPositions.includes('ALL') || r.validPositions.includes(position)
    );
}

// Get all routes with optional filtering
export function getFilteredRoutes(options = {}) {
    const { category, position, search } = options;

    let routes = Object.values(ROUTE_TEMPLATES);

    if (category && category !== 'all') {
        routes = routes.filter(r => r.category === category);
    }

    if (position && position !== 'all') {
        routes = routes.filter(r =>
            r.validPositions.includes('ALL') || r.validPositions.includes(position)
        );
    }

    if (search) {
        const searchLower = search.toLowerCase();
        routes = routes.filter(r =>
            r.name.toLowerCase().includes(searchLower) ||
            r.description.toLowerCase().includes(searchLower)
        );
    }

    return routes;
}

// Check if a route is "unusual" for a position (for warning display)
export function isUnusualRouteForPosition(routeId, position) {
    const route = ROUTE_TEMPLATES[routeId];
    if (!route) return false;

    // If route is valid for ALL, it's not unusual
    if (route.validPositions.includes('ALL')) return false;

    // If position is in valid positions, it's not unusual
    if (route.validPositions.includes(position)) return false;

    // Otherwise it's unusual
    return true;
}

export default ROUTE_TEMPLATES;
