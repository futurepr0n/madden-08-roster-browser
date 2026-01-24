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
};

export const playersApi = {
  getAll: () => api.get('/players'),
  get: (id) => api.get(`/players/${id}`),
  update: (player) => api.put('/players', player),
  getDepthCharts: (teamId) => api.get(`/players/depth-charts/${teamId}`),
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
  download: async (fileName) => {
    const res = await fetch(`/api/explorer/download?fileName=${encodeURIComponent(fileName || '')}`);
    if (!res.ok) throw new Error(await res.text());
    return res.blob();
  }
};

export default api;
