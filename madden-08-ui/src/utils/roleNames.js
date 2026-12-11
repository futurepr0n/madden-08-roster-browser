/**
 * PROL/PRL2 player role mappings for Madden 08.
 * Values derived from UIS_LIB_PLAYERROLES.dat cross-reference analysis.
 * 45 = None (default for ~86% of players).
 */

export const ROLE_NAMES = {
  0: 'Franchise QB',
  1: 'Shutdown Corner',
  2: 'Defensive Enforcer',
  3: 'Run Stopper',
  4: 'Speed Rusher',
  5: 'Power Rusher',
  6: 'Coverage LB',
  7: 'Playmaker',
  8: 'Project Player',
  9: 'Possession WR',
  10: 'Deep Threat WR',
  11: 'Go-To WR',
  12: 'Elusive Back',
  13: 'Power Back',
  14: 'Blocking Back',
  15: 'Kick/Punt Returner',
  16: 'Accurate Kicker',
  17: 'Coffin Corner Punter',
  18: 'Run Blocker',
  19: 'Pass Blocker',
  20: 'Shutdown Safety',
  21: 'Versatile Back',
  22: 'Blitzing LB',
  23: 'Slot WR',
  24: 'Receiving TE',
  25: 'Blocking TE',
  26: 'Hit Stick Safety',
  27: 'Zone Corner',
  28: 'Force of Nature',
  29: 'Scrambler QB',
  30: 'Gritty Veteran',
  31: 'Clutch Performer',
  32: 'Team Leader',
  33: 'Fan Favorite',
  34: 'Disruptive Force',
  35: 'Return Specialist',
  36: 'Locker Room Cancer',
  37: 'Field General',
  38: 'Game Manager',
  39: 'Red Zone Threat',
  40: 'Third Down Back',
  41: 'Goal Line Back',
  42: 'Hybrid Safety',
  43: 'Nickel Corner',
  44: 'Coverage Safety',
  45: 'None'
};

export const ROLE_NONE = 45;

/**
 * Get the display name for a PROL/PRL2 value.
 */
export function getRoleName(roleValue) {
  return ROLE_NAMES[roleValue] || `Role ${roleValue}`;
}

/**
 * Get a color for a role badge based on role category.
 */
export function getRoleColor(roleValue) {
  if (roleValue === ROLE_NONE || roleValue === undefined) return null;

  // Offensive roles
  if ([0, 9, 10, 11, 12, 13, 14, 21, 23, 24, 25, 29, 38, 39, 40, 41].includes(roleValue))
    return { bg: 'rgba(234, 179, 8, 0.2)', text: '#facc15', border: 'rgba(234, 179, 8, 0.4)' };

  // Defensive roles
  if ([1, 2, 3, 4, 5, 6, 20, 22, 26, 27, 28, 34, 42, 43, 44].includes(roleValue))
    return { bg: 'rgba(59, 130, 246, 0.2)', text: '#60a5fa', border: 'rgba(59, 130, 246, 0.4)' };

  // Special teams
  if ([15, 16, 17, 35].includes(roleValue))
    return { bg: 'rgba(34, 197, 94, 0.2)', text: '#4ade80', border: 'rgba(34, 197, 94, 0.4)' };

  // Leadership/personality
  if ([7, 8, 18, 19, 30, 31, 32, 33, 36, 37].includes(roleValue))
    return { bg: 'rgba(168, 85, 247, 0.2)', text: '#c084fc', border: 'rgba(168, 85, 247, 0.4)' };

  return { bg: 'rgba(100, 100, 100, 0.2)', text: '#a1a1aa', border: 'rgba(100, 100, 100, 0.4)' };
}
