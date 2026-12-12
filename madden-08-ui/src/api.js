import axios from 'axios';

// Use relative path to leverage Vite Proxy (avoiding CORS/Firewall issues)
const API_URL = '/api';

const api = axios.create({
  baseURL: API_URL,
  headers: {
    'Content-Type': 'application/json',
  },
});

export const fileApi = {
  open: (path) => api.post('/file/open', { path }),
  save: () => api.post('/file/save'),
  close: () => api.post('/file/close'),
  reload: () => api.post('/file/reload'),
};

export const playersApi = {
  getAll: () => api.get('/players'),
  get: (id) => api.get(`/players/${id}`),
  update: (player) => api.put('/players', player),
  getDepthCharts: (teamId, source = 'auto') =>
    api.get(`/players/depth-charts/${teamId}?source=${source}`),
  updateDepthChart: (teamId, position, playerOrder) =>
    api.put(`/players/depth-charts/${teamId}/${position}`, { playerOrder }),
};

export const teamsApi = {
  getAll: () => api.get('/teams'),
  getFantasyTeams: () => api.get('/teams/fantasy'),
  getRoster: (id) => api.get(`/teams/${id}/roster`),
  getSummary: (id) => api.get(`/teams/${id}/summary`),
  update: (team) => api.put('/teams', team),
};

export const stadiumsApi = {
  getAll: () => api.get('/stadiums'),
  update: (stadium) => api.put('/stadiums', stadium),
};

export const citiesApi = {
  getAll: () => api.get('/cities'),
  update: (city) => api.put('/cities', city),
};

export const coachesApi = {
  getAll: () => api.get('/coaches'),
  update: (coach) => api.put('/coaches', coach),
  getMetadata: () => api.get('/coaches/metadata'),
};

export const tradesApi = {
  getFileType: () => api.get('/trades/filetype'),
  validate: (request) => api.post('/trades/validate', request),
  execute: (request) => api.post('/trades/execute', request),
};

export const draftApi = {
  getAll: () => api.get('/draft'),
  update: (pick) => api.put('/draft', pick),
};

export const playbookApi = {
  // === Current file endpoints (for uploaded .db files) ===
  getTables: async () => {
    const res = await api.get('/playbook/tables');
    return res.data;
  },
  getRoutes: async () => {
    const res = await api.get('/playbook/routes');
    return res.data;
  },
  getOffensiveSetup: async () => {
    const res = await api.get('/playbook/setup/offense');
    return res.data;
  },
  getDefensiveSetup: async () => {
    const res = await api.get('/playbook/setup/defense');
    return res.data;
  },
  // ARTL table - contains bezier control points for play diagram rendering
  getArtl: async () => {
    const res = await api.get('/playbook/artl');
    return res.data;
  },
  // PBFM table - formations
  getFormations: async () => {
    const res = await api.get('/playbook/formations');
    return res.data;
  },
  // PLYL table - play definitions
  getPlays: async () => {
    const res = await api.get('/playbook/plays');
    return res.data;
  },
  getTable: async (tableName) => {
    const res = await api.get(`/playbook/table/${tableName}`);
    return res.data;
  },

  // Get playbook data from currently loaded TDB file (standalone .db playbook)
  getCurrentPlaybook: async () => {
    const res = await api.get('/playbook/current');
    return res.data;
  },

  // Close the currently loaded standalone .db playbook file
  closeCurrentPlaybook: async () => {
    const res = await api.post('/playbook/current/close');
    return res.data;
  },

  // Close all playbook-related state (file handle + session copy)
  closeAll: async () => {
    const res = await api.post('/playbook/close-all');
    return res.data;
  },

  // === GAMEDATA.dat endpoints (load playbooks by team) ===

  // Get status of GAMEDATA.dat and list of available playbooks
  getGameDataStatus: async () => {
    const res = await api.get('/playbook/gamedata/status');
    return res.data;
  },

  // Set a custom GAMEDATA.dat path (for hosted files)
  setGameDataPath: async (path) => {
    const res = await api.post('/playbook/gamedata/setpath', { path });
    return res.data;
  },

  // Reset to default GAMEDATA.dat path (user's Documents folder)
  resetGameDataPath: async () => {
    const res = await api.post('/playbook/gamedata/resetpath');
    return res.data;
  },

  // Get playbook by GAMEDATA.dat entry index
  getPlaybookByEntry: async (entryIndex) => {
    const res = await api.get(`/playbook/gamedata/${entryIndex}`);
    return res.data;
  },

  // Get team playbook by team index (0-31) and type ('offensive'/'defensive')
  getTeamPlaybook: async (teamIndex, type) => {
    const res = await api.get(`/playbook/team/${teamIndex}/${type}`);
    return res.data;
  },

  // Update routes in a playbook (writes to session copy)
  updateRoutes: async (entryIndex, changes) => {
    const res = await api.put('/playbook/routes', {
      entryIndex,
      changes: changes.map(c => ({
        playId: c.playId,
        slotIndex: c.slotIndex,
        routePoints: c.routePoints.map(p => ({
          xOffset: p.xOffset,
          yOffset: p.yOffset,
          command: p.command,
          controlU: p.controlU || 0,
          controlV: p.controlV || 0,
          controlType: p.controlType || 0
        }))
      }))
    });
    return res.data;
  },

  // Download the modified GAMEDATA.dat session copy
  downloadGameData: async () => {
    const res = await fetch('/api/playbook/gamedata/download');
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Download failed');
    }
    return res.blob();
  },

  // Save session copy back to original GAMEDATA.dat
  saveGameData: async () => {
    const res = await api.post('/playbook/gamedata/save');
    return res.data;
  },

  // Discard session copy and revert to original
  resetGameData: async () => {
    const res = await api.post('/playbook/gamedata/reset');
    return res.data;
  },

  // Deploy modified GAMEDATA.dat to Documents folder
  deployToDocuments: async () => {
    const res = await api.post('/playbook/gamedata/deploy-to-documents');
    return res.data;
  },

  // === Entry Management Endpoints ===

  // Get all 79 GAMEDATA.dat entries with metadata
  getAllEntries: async () => {
    const res = await api.get('/playbook/entries');
    return res.data;
  },

  // Export a playbook entry as .db file
  exportEntry: async (index) => {
    const res = await fetch(`/api/playbook/entry/${index}/export`);
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Export failed');
    }
    return res.blob();
  },

  // Import a .db file to replace a playbook entry
  importEntry: async (index, file) => {
    const formData = new FormData();
    formData.append('file', file);
    const res = await fetch(`/api/playbook/entry/${index}/import`, {
      method: 'POST',
      body: formData
    });
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Import failed');
    }
    return res.json();
  },

  // Copy a playbook entry to another slot
  copyEntry: async (sourceIndex, targetIndex) => {
    const res = await api.post('/playbook/entry/copy', { sourceIndex, targetIndex });
    return res.data;
  },

  // Reset a playbook entry to original
  resetEntry: async (index) => {
    const res = await api.post(`/playbook/entry/${index}/reset`);
    return res.data;
  },

  // === Play/Formation Field Editing ===

  // Update play fields (name, type) in a GAMEDATA.dat entry
  updatePlayFields: async (entryIndex, changes) => {
    const res = await api.put('/playbook/plays/fields', {
      entryIndex,
      changes: changes.map(c => ({
        playId: c.playId,
        name: c.name ?? null,
        playType: c.playType ?? null
      }))
    });
    return res.data;
  },

  // Update formation fields (name) in a GAMEDATA.dat entry
  updateFormationFields: async (entryIndex, changes) => {
    const res = await api.put('/playbook/formations/fields', {
      entryIndex,
      changes: changes.map(c => ({
        formationId: c.formationId,
        name: c.name ?? null
      }))
    });
    return res.data;
  },

  // Validate a playbook entry for cross-reference integrity and structure
  validateEntry: async (index) => {
    const res = await api.get(`/playbook/entry/${index}/validate`);
    return res.data;
  },

  // === Formation Management Endpoints ===

  // Get formations for a playbook entry from GAMEDATA.dat
  getEntryFormations: async (entryIndex) => {
    const res = await api.get(`/playbook/entry/${entryIndex}/formations`);
    return res.data;
  },

  // Duplicate a formation
  duplicateFormation: async (entryIndex, sourceFormationId, newName) => {
    const res = await api.post(`/playbook/entry/${entryIndex}/formations/duplicate`, {
      sourceFormationId,
      newName
    });
    return res.data;
  },

  // Update formation positions
  // Formation families -> sets (PBST/SETL) with positions; sets are what the game lines up from
  getFormationSets: async (entryIndex) => {
    const res = await api.get(`/playbook/entry/${entryIndex}/formation-sets`);
    return res.data;
  },

  // Move players in one formation set (rejects moves that would leave the field)
  updateSetPositions: async (entryIndex, setlId, positions) => {
    const res = await api.put(`/playbook/entry/${entryIndex}/sets/${setlId}/positions`, { positions });
    return res.data;
  },

  updateFormationPositions: async (entryIndex, formationId, positions) => {
    const res = await api.put(`/playbook/entry/${entryIndex}/formations/${formationId}/positions`, {
      positions
    });
    return res.data;
  },

  // Reassign plays to a different formation
  reassignPlays: async (entryIndex, playIds, newFormationId) => {
    const res = await api.post(`/playbook/entry/${entryIndex}/plays/reassign`, {
      playIds,
      newFormationId
    });
    return res.data;
  },

  // === Playground Management Endpoints ===

  // Get list of all playground files with metadata
  getPlaygroundFiles: async () => {
    const res = await api.get('/playbook/playground/files');
    return res.data;
  },

  // Cleanup old playground files (keeps most recent by default)
  cleanupPlayground: async (keepRecent = true, keepCount = 3) => {
    const res = await api.post(`/playbook/playground/cleanup?keepRecent=${keepRecent}&keepCount=${keepCount}`);
    return res.data;
  }
};

// TERF Archive API - for working with .dat files
export const terfApi = {
  // Upload a .dat file
  upload: async (file) => {
    const formData = new FormData();
    formData.append('file', file);
    const res = await fetch('/api/terf/upload', {
      method: 'POST',
      body: formData
    });
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Upload failed');
    }
    return res.json();
  },

  // Get currently loaded TERF file info
  getCurrent: async () => {
    const res = await api.get('/terf/current');
    return res.data;
  },

  // Clear the TERF cache
  clear: async () => {
    const res = await api.post('/terf/clear');
    return res.data;
  },

  // Load a .dat file from a local path
  loadFromPath: async (path) => {
    const res = await api.post('/terf/load', { path });
    return res.data;
  },

  // Get entry details
  getEntry: async (index) => {
    const res = await api.get(`/terf/entry/${index}`);
    return res.data;
  },

  // Get entry as playbook data
  getEntryAsPlaybook: async (index) => {
    const res = await api.get(`/terf/entry/${index}/playbook`);
    return res.data;
  },

  // Get only playbook entries
  getPlaybooks: async () => {
    const res = await api.get('/terf/playbooks');
    return res.data;
  },

  // Download entry as .db file
  downloadEntry: async (index, filename) => {
    const url = `/api/terf/entry/${index}/download${filename ? `?filename=${encodeURIComponent(filename)}` : ''}`;
    const res = await fetch(url);
    if (!res.ok) throw new Error('Download failed');
    return res.blob();
  },

  // Classify all entries by probing TDB table contents
  classify: async () => {
    const res = await api.post('/terf/classify');
    return res.data;
  },

  // Load a TERF entry for editing via ExplorerController
  loadEntryForEditing: async (index) => {
    const res = await api.post(`/terf/entry/${index}/edit`);
    return res.data;
  },

  // Save edited entry back into the TERF archive
  saveEntryBack: async (index) => {
    const res = await api.post(`/terf/entry/${index}/save-back`);
    return res.data;
  },

  // Discard edits and close editing session
  discardEdit: async (index) => {
    const res = await api.post(`/terf/entry/${index}/discard-edit`);
    return res.data;
  },

  // Get current editing status
  getEditStatus: async () => {
    const res = await api.get('/terf/edit-status');
    return res.data;
  },

  // Browse available .dat files from samples directories
  browseDataFiles: async () => {
    const res = await api.get('/terf/browse');
    return res.data;
  },

  // Load a TERF file with lazy (metadata-only) loading
  loadLazy: async (path) => {
    const res = await api.post('/terf/load-lazy', { path });
    return res.data;
  },

  // Get texture preview for an entry (returns base64 PNG)
  getEntryPreview: async (index) => {
    const res = await api.get(`/terf/entry/${index}/preview`);
    return res.data;
  },

  // List TERF-valid files in the active workspace
  getWorkspaceFiles: async () => {
    const res = await api.get('/terf/workspace-files');
    return res.data;
  }
};

export const explorerApi = {
  upload: async (file) => {
    const formData = new FormData();
    formData.append('file', file);
    const res = await fetch('/api/explorer/upload', {
      method: 'POST',
      body: formData
    });
    if (!res.ok) throw new Error(await res.text());
    return res.json();
  },
  getTables: async () => {
    const res = await fetch('/api/explorer/tables');
    if (!res.ok) throw new Error(await res.text());
    return res.json();
  },
  getRecords: async (tableName) => {
    const res = await fetch(`/api/explorer/table/${tableName}`);
    if (!res.ok) throw new Error(await res.text());
    return res.json();
  },
  getSchema: async (tableName) => {
    const res = await fetch(`/api/explorer/table/${tableName}/schema`);
    if (!res.ok) throw new Error(await res.text());
    return res.json();
  },
  updateField: async (tableName, recordIndex, fieldName, value) => {
    const res = await fetch(`/api/explorer/table/${tableName}/field`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ recordIndex, fieldName, value })
    });
    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.error || 'Update failed');
    }
    return res.json();
  },
  save: async () => {
    const res = await fetch('/api/explorer/save', { method: 'POST' });
    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.error || 'Save failed');
    }
    return res.json();
  },
  download: async (fileName) => {
    const res = await fetch(`/api/explorer/download?fileName=${encodeURIComponent(fileName || '')}`);
    if (!res.ok) throw new Error(await res.text());
    return res.blob();
  },
  // Check if the currently loaded file is a playbook or roster
  getFileType: async () => {
    const res = await fetch('/api/explorer/filetype');
    if (!res.ok) throw new Error(await res.text());
    return res.json();
  }
};

// CSV Export/Import API
export const csvApi = {
  // Export a table as CSV file
  exportCsv: async (tableName, includeSchema = true) => {
    const res = await fetch(`/api/export/csv/${tableName}?includeSchema=${includeSchema}`);
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Export failed');
    }
    return res.blob();
  },

  // Get table schema as CSV (headers only)
  getSchema: async (tableName) => {
    const res = await fetch(`/api/export/csv/${tableName}/schema`);
    if (!res.ok) {
      const text = await res.text();
      try {
        const err = JSON.parse(text);
        throw new Error(err.error || 'Schema export failed');
      } catch {
        throw new Error(text || 'Schema export failed');
      }
    }
    return res.blob();
  },

  // Get table schema as JSON (for UI display)
  getSchemaJson: async (tableName) => {
    const res = await fetch(`/api/export/schema/${tableName}`);
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Schema fetch failed');
    }
    return res.json();
  },

  // Get all tables info
  getTables: async () => {
    const res = await fetch('/api/export/tables');
    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Tables fetch failed');
    }
    return res.json();
  },

  // Import CSV with validation
  importCsv: async (tableName, file, options = {}) => {
    const formData = new FormData();
    formData.append('file', file);

    const params = new URLSearchParams();
    if (options.skipInvalidRows) params.append('skipInvalidRows', 'true');
    if (options.validateOnly) params.append('validateOnly', 'true');

    const url = `/api/import/csv/${tableName}${params.toString() ? '?' + params.toString() : ''}`;
    const res = await fetch(url, {
      method: 'POST',
      body: formData
    });

    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.error || 'Import failed');
    }
    return res.json();
  },

  // Preview/validate CSV without applying changes
  previewImport: async (tableName, file) => {
    return csvApi.importCsv(tableName, file, { validateOnly: true });
  }
};

// Files API - for managing hosted/sample files
export const filesApi = {
  // Get all available sample files
  getAvailable: async () => {
    const res = await api.get('/files/available');
    return res.data;
  },

  // Load a hosted file with copy-on-write
  load: async (path) => {
    const res = await api.post('/files/load', { path });
    return res.data;
  },

  // Get path to a hosted file by name
  getPath: async (name) => {
    const res = await api.get(`/files/path?name=${encodeURIComponent(name)}`);
    return res.data;
  },

  // Playground file management
  playground: {
    // List all files in the playground directory
    list: async () => {
      const res = await api.get('/files/playground/list');
      return res.data;
    },

    // Download a playground file
    download: (fileName) => {
      return `${api.defaults.baseURL}/files/playground/download/${encodeURIComponent(fileName)}`;
    },

    // Rename a playground file
    rename: async (oldName, newName) => {
      const res = await api.post('/files/playground/rename', { oldName, newName });
      return res.data;
    },

    // Delete a playground file
    delete: async (fileName) => {
      const res = await api.delete(`/files/playground/${encodeURIComponent(fileName)}`);
      return res.data;
    },

    // Duplicate a playground file
    duplicate: async (sourceName, newName = null) => {
      const res = await api.post('/files/playground/duplicate', { sourceName, newName });
      return res.data;
    },

    // Clear all playground files
    clear: async () => {
      const res = await api.delete('/files/playground/clear');
      return res.data;
    }
  }
};

// File Analysis API
export const analysisApi = {
  analyze: async (path) => {
    const res = await api.post('/analysis/analyze', { path });
    return res.data;
  }
};

// Workspace API
export const workspaceApi = {
  getSources: async () => {
    const res = await api.get('/workspace/sources');
    return res.data;
  },
  create: async (source) => {
    const res = await api.post('/workspace/create', { source });
    return res.data;
  },
  // mode: 'game' | 'folder' | 'file'
  preview: async (mode, path) => (await api.get('/workspace/create-preview', { params: { mode, path: path || undefined } })).data,
  createFrom: async (mode, path, slot) => (await api.post('/workspace/create', { mode, path: path || null, slot: slot || null })).data,
  upgrade: async (id) => (await api.post(`/workspace/upgrade/${id}`)).data,
  cancelCreate: async (id) => (await api.post(`/workspace/create-cancel/${id}`)).data,
  files2: async () => (await api.get('/workspace/files2')).data,
  replace: async (relPath, newFile) => (await api.post('/workspace/replace', { relPath, newFile })).data,
  undoSwap: async (relPath) => (await api.post('/workspace/undo-swap', { relPath })).data,
  reset: async (relPath, useCurrentSource) => (await api.post('/workspace/reset', { relPath, useCurrentSource: !!useCurrentSource })).data,
  getCreateProgress: async (id) => {
    const res = await api.get(`/workspace/create-progress/${id}`);
    return res.data;
  },
  list: async () => {
    const res = await api.get('/workspace/list');
    return res.data;
  },
  activate: async (id) => {
    const res = await api.post(`/workspace/activate/${id}`);
    return res.data;
  },
  getActive: async () => {
    const res = await api.get('/workspace/active');
    return res.data;
  },
  getFiles: async (filter) => {
    const params = filter ? `?filter=${encodeURIComponent(filter)}` : '';
    const res = await api.get(`/workspace/files${params}`);
    return res.data;
  },
  openFile: async (fileName, action) => {
    const res = await api.post('/workspace/open-file', { fileName, action });
    return res.data;
  },
  deactivate: async () => {
    const res = await api.post('/workspace/deactivate');
    return res.data;
  },
  delete: async (id) => {
    const res = await api.delete(`/workspace/${id}`);
    return res.data;
  }
};

// Portrait API
export const portraitApi = {
  getStatus: async () => {
    const res = await api.get('/portrait/status');
    return res.data;
  },
  getUrl: (pgid) => `/api/portrait/${pgid}`,
  getBase64: async (pgid) => {
    const res = await api.get(`/portrait/${pgid}/base64`);
    return res.data;
  },
  getBatch: async (pgids) => {
    const res = await api.post('/portrait/batch', { pgids });
    return res.data;
  },
  load: async (path) => {
    const res = await api.post('/portrait/load', { path });
    return res.data;
  }
};

export default api;

// === Mod kit: install the active workspace (the mod project) into the game ===
export const modkitApi = {
  preview: async (targetDir) => (await api.get('/modkit/preview', { params: targetDir ? { targetDir } : {} })).data,
  setRosterTargets: async (files) => (await api.post('/modkit/roster-targets', { files })).data,
  install: async (targetDir) => (await api.post('/modkit/install', { targetDir: targetDir || null })).data,
  undo: async (targetDir, force = false) => (await api.post('/modkit/undo', { targetDir: targetDir || null, force })).data,
  restore: async (targetDir) => (await api.post('/modkit/restore', { targetDir: targetDir || null })).data,
  check: async () => (await api.get('/modkit/check')).data,
  buttonLabels: async () => (await api.get('/modkit/buttonlabels')).data,
  setButtonLabels: async (style) => (await api.post('/modkit/buttonlabels', { style })).data,
  fix: async (ids) => (await api.post('/modkit/check/fix', { ids })).data,
  gamepad: async () => (await api.get('/modkit/gamepad')).data,
  applyGamepad: async (style) => (await api.post('/modkit/gamepad', { style })).data,
  gamepadPreviewUrl: (style, button, bust = '') => `${api.defaults.baseURL}/modkit/gamepad/preview/${style}/${button}${bust ? `?v=${bust}` : ''}`,
  uploadGamepadCustom: async (button, file) => {
    const fd = new FormData(); fd.append('file', file);
    return (await api.post(`/modkit/gamepad/custom/${button}`, fd)).data;
  },
  deleteGamepadCustom: async (button) => (await api.delete(`/modkit/gamepad/custom/${button}`)).data,
};

const packForm = (file, extra = {}) => { const f = new FormData(); f.append('file', file); Object.entries(extra).forEach(([k, v]) => f.append(k, v)); return f; };
export const packApi = {
  export: async (meta) => {
    const r = await api.post('/modkit/pack/export', meta, { responseType: 'blob' });
    const name = (r.headers['content-disposition'] || '').match(/filename="?([^";]+)/)?.[1] || 'pack.m08pack';
    return { blob: r.data, name, summary: r.headers['x-pack-summary'], warnings: r.headers['x-pack-warnings'] ? decodeURIComponent(r.headers['x-pack-warnings']).split(' | ') : [] };
  },
  preview: async (file) => (await api.post('/modkit/pack/preview', packForm(file))).data,
  apply: async (file, overwrite) => (await api.post('/modkit/pack/apply', packForm(file, { overwrite: overwrite.join(',') }))).data,
  franchises: async () => (await api.get('/modkit/pack/franchises')).data,
  applyFranchises: async (file, names, overwriteAll) => (await api.post('/modkit/pack/franchise', packForm(file, { names: names.join('|'), overwriteAll: String(!!overwriteAll) }))).data,
};

export const settingsApi = {
  get: async () => (await api.get('/settings')).data,
  save: async (folders) => (await api.post('/settings', folders)).data,
};
