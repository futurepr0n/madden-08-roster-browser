import React, { useState, useEffect } from 'react';
import { explorerApi } from '../api';

export function TableExplorer({ onFileLoaded }) {
    const [tables, setTables] = useState([]);
    const [selectedTable, setSelectedTable] = useState(null);
    const [records, setRecords] = useState([]);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState(null);
    const [uploading, setUploading] = useState(false);

    useEffect(() => {
        loadTables();
    }, []);

    const loadTables = async () => {
        try {
            setLoading(true);
            const data = await explorerApi.getTables();
            setTables(data.tables || []);
            setError(null);
        } catch (err) {
            setError(err.message);
        } finally {
            setLoading(false);
        }
    };

    const handleTableSelect = async (e) => {
        const value = e.target.value;
        setSelectedTable(value);
        if (!value) {
            setRecords([]);
            return;
        }

        try {
            setLoading(true);
            const data = await explorerApi.getRecords(value);
            setRecords(data.records || []);
            setError(null);
        } catch (err) {
            setError(err.message);
        } finally {
            setLoading(false);
        }
    };

    const handleFileUpload = async (e) => {
        const file = e.target.files[0];
        if (!file) return;

        // Validation
        const MAX_SIZE = 10 * 1024 * 1024; // 10MB
        const ALLOWED_EXTS = ['.ros', '.fra', '.db', '.net'];
        const fileExt = file.name.substring(file.name.lastIndexOf('.')).toLowerCase();

        if (file.size > MAX_SIZE) {
            alert(`File is too large (${(file.size / 1024 / 1024).toFixed(2)}MB). Max size is 10MB.`);
            return;
        }

        if (!ALLOWED_EXTS.includes(fileExt)) {
            alert(`Invalid file type. Allowed: ${ALLOWED_EXTS.join(', ')}`);
            return;
        }

        try {
            setUploading(true);
            const result = await explorerApi.upload(file);
            // Notify parent to update the current file state
            if (onFileLoaded) {
                onFileLoaded(result);
            }
            // Reload tables
            loadTables();
            setSelectedTable(null);
            setRecords([]);
            alert(`Loaded: ${result.originalName}`);
        } catch (err) {
            alert("Upload failed: " + err.message);
        } finally {
            setUploading(false);
        }
    };

    const FIELD_DESCRIPTIONS = {
        'PGID': 'Player ID Number',
        'PGSL': 'Player Grass Sleeves',
        'PTSL': 'Player Turf Sleeves',
        'PSTM': 'Player Stamina',
        'POID': 'Player Original ID#',
        'PSKI': 'Player Skin Color',
        'PTAL': 'Player Tatoo Left',
        'PTAR': 'Player Tatoo Right'
    };

    return (
        <div className="glass-panel" style={{ height: '100%', display: 'flex', flexDirection: 'column', gap: '1rem', padding: '1rem' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', borderBottom: '1px solid var(--glass-border)', paddingBottom: '1rem' }}>
                <h2 style={{ margin: 0 }}>Table Explorer</h2>

                <div style={{ display: 'flex', gap: '1rem', alignItems: 'center' }}>
                    <label className="btn btn-secondary">
                        {uploading ? 'Uploading...' : 'Upload/Switch File'}
                        <input type="file" style={{ display: 'none' }} onChange={handleFileUpload} accept=".ros,.fra,.db,.net" disabled={uploading} />
                    </label>

                    <select
                        value={selectedTable || ''}
                        onChange={handleTableSelect}
                        className="form-control"
                        style={{ minWidth: '200px' }}
                    >
                        <option value="">Select a Table...</option>
                        {tables.map(t => (
                            <option key={t.name} value={t.name}>
                                {t.name} ({t.recordCount})
                            </option>
                        ))}
                    </select>
                </div>
            </div>

            {error && (
                <div style={{ color: '#ff6b6b', background: 'rgba(255, 107, 107, 0.1)', padding: '1rem', borderRadius: '4px' }}>
                    Error: {error}
                </div>
            )}

            <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px', padding: '1rem' }}>
                {loading ? (
                    <div style={{ textAlign: 'center', padding: '2rem' }}>Loading data...</div>
                ) : records.length > 0 ? (
                    <div style={{ overflowX: 'auto' }}>
                        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.9rem' }}>
                            <thead>
                                <tr>
                                    {Object.keys(records[0]).map(key => (
                                        <th
                                            key={key}
                                            style={{
                                                textAlign: 'left',
                                                padding: '8px',
                                                borderBottom: '1px solid var(--glass-border)',
                                                color: 'var(--accent-color)',
                                                minWidth: '100px',
                                                cursor: FIELD_DESCRIPTIONS[key] ? 'help' : 'default'
                                            }}
                                            title={FIELD_DESCRIPTIONS[key] || ''}
                                        >
                                            {key}
                                        </th>
                                    ))}
                                </tr>
                            </thead>
                            <tbody>
                                {records.map((row, i) => (
                                    <tr key={i} style={{ borderBottom: '1px solid rgba(255,255,255,0.05)' }}>
                                        {Object.values(row).map((val, j) => (
                                            <td key={j} style={{ padding: '8px' }}>
                                                {typeof val === 'object' ? JSON.stringify(val) : val}
                                            </td>
                                        ))}
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                ) : (
                    <div style={{ textAlign: 'center', color: 'var(--text-muted)', paddingTop: '4rem' }}>
                        Select a table to view records.
                    </div>
                )}
            </div>
        </div>
    );
}
