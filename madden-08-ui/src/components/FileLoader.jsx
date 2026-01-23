import React, { useState } from 'react';
import { fileApi } from '../api';

export function FileLoader({ onFileOpened }) {
    const [path, setPath] = useState('');
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState(null);

    const handleSubmit = async (e) => {
        e.preventDefault();
        setLoading(true);
        setError(null);
        try {
            const cleanPath = path.replace(/"/g, '');
            await fileApi.open(cleanPath);
            onFileOpened(cleanPath);
        } catch (err) {
            setError(err.response?.data?.message || err.message);
        } finally {
            setLoading(false);
        }
    };

    return (
        <div className="glass-panel" style={{ padding: '2rem', maxWidth: '500px', margin: '4rem auto', textAlign: 'center' }}>
            <h2 style={{ fontSize: '1.5rem', fontWeight: 'bold', marginBottom: '1.5rem' }}>Open Madden 08 File</h2>
            <p style={{ color: 'var(--text-muted)', marginBottom: '1rem' }}>Enter the absolute path to your .FRA or .ROS file.</p>
            <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
                <input
                    type="text"
                    value={path}
                    onChange={(e) => setPath(e.target.value)}
                    placeholder="C:\Games\Madden NFL 08\ROSTER.ROS"
                />
                {error && <div style={{ color: 'var(--error-color)', fontSize: '0.9rem' }}>{error}</div>}
                <button type="submit" className="btn" disabled={loading} style={{ width: '100%' }}>
                    {loading ? 'Opening...' : 'Load File'}
                </button>
            </form>
        </div>
    );
}
