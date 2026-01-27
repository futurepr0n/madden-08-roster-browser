import React, { useState, useEffect } from 'react';
import { stadiumsApi, citiesApi } from '../api';
import { FileRequiredPrompt } from './FileRequiredPrompt';

const STADIUM_TYPE_MAP = { 0: 'Current', 1: 'Created', 2: 'Fantasy' };

export function Stadiums({ currentFile }) {
    const [stadiums, setStadiums] = useState([]);
    const [cities, setCities] = useState({});
    const [loading, setLoading] = useState(true);
    const [editingStadium, setEditingStadium] = useState(null);
    const [editName, setEditName] = useState('');
    const [editRating, setEditRating] = useState(0);
    const [saving, setSaving] = useState(false);

    useEffect(() => {
        const fetchData = async () => {
            try {
                setLoading(true);
                const [stadiumsRes, citiesRes] = await Promise.all([
                    stadiumsApi.getAll(),
                    citiesApi.getAll()
                ]);
                setStadiums(stadiumsRes.data);

                const cityMap = {};
                citiesRes.data.forEach(c => { cityMap[c.id] = c.name; });
                setCities(cityMap);
            } catch (err) {
                console.error("Failed to load stadiums", err);
            } finally {
                setLoading(false);
            }
        };
        fetchData();
    }, []);

    const handleEdit = (stadium) => {
        setEditingStadium(stadium);
        setEditName(stadium.name);
        setEditRating(stadium.rating);
    };

    const handleSave = async () => {
        if (!editingStadium) return;
        setSaving(true);
        try {
            const updated = { ...editingStadium, name: editName, rating: editRating };
            await stadiumsApi.update(updated);
            setStadiums(stadiums.map(s => s.id === editingStadium.id ? updated : s));
            setEditingStadium(null);
        } catch (err) {
            alert("Failed to save: " + err.message);
        } finally {
            setSaving(false);
        }
    };

    const getRatingColor = (rating) => {
        if (rating >= 90) return '#27ae60';
        if (rating >= 80) return '#f39c12';
        if (rating >= 70) return '#e67e22';
        return '#c0392b';
    };

    if (loading) return <div className="glass-panel" style={{ padding: '2rem', textAlign: 'center' }}>Loading stadiums...</div>;

    return (
        !currentFile ? (
            <FileRequiredPrompt />
        ) : (
            <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
            <div className="glass-panel" style={{ padding: '1.5rem', marginBottom: '1rem' }}>
                <h1 style={{ margin: 0 }}>Stadiums</h1>
                <div style={{ color: 'var(--text-muted)', marginTop: '0.5rem' }}>
                    {stadiums.length} stadiums loaded
                </div>
            </div>

            <div className="glass-panel" style={{ flex: 1, padding: '1.5rem', overflow: 'auto' }}>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))', gap: '1rem' }}>
                    {stadiums.map(stadium => (
                        <div
                            key={stadium.id}
                            className="glass-panel"
                            style={{ padding: '1.25rem', border: '1px solid var(--border-color)', borderRadius: '8px' }}
                        >
                            <div style={{ marginBottom: '1rem' }}>
                                <h3 style={{ margin: '0 0 0.5rem 0' }}>{stadium.name}</h3>
                                <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>
                                    {cities[stadium.cityId] || 'Unknown City'}
                                </div>
                            </div>

                            <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.75rem' }}>
                                <span style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Rating:</span>
                                <span style={{ color: getRatingColor(stadium.rating), fontWeight: 'bold' }}>
                                    {stadium.rating}/99
                                </span>
                            </div>

                            <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.75rem' }}>
                                <span style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Capacity:</span>
                                <span style={{ fontWeight: 'bold' }}>{stadium.totalCapacity?.toLocaleString() || 'N/A'}</span>
                            </div>

                            <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.75rem' }}>
                                <span style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Age:</span>
                                <span>{stadium.age} years</span>
                            </div>

                            <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '1rem' }}>
                                <span style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Type:</span>
                                <span>{STADIUM_TYPE_MAP[stadium.type]}</span>
                            </div>

                            <button
                                className="btn"
                                onClick={() => handleEdit(stadium)}
                                style={{ width: '100%' }}
                            >
                                Edit Stadium
                            </button>
                        </div>
                    ))}
                </div>
            </div>

            {editingStadium && (
                <div style={{ 
                    position: 'fixed', 
                    top: 0, 
                    left: 0, 
                    right: 0, 
                    bottom: 0, 
                    background: 'rgba(0,0,0,0.8)', 
                    display: 'flex', 
                    justifyContent: 'center', 
                    alignItems: 'center', 
                    zIndex: 1000 
                }}>
                    <div className="glass-panel" style={{ 
                        width: '400px', 
                        padding: '2rem',
                        borderRadius: '12px'
                    }}>
                        <h2 style={{ marginTop: 0 }}>Edit Stadium</h2>
                        
                        <div style={{ marginBottom: '1.25rem' }}>
                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Name</label>
                            <input
                                type="text"
                                value={editName}
                                onChange={(e) => setEditName(e.target.value)}
                                style={{ 
                                    width: '100%', 
                                    padding: '0.75rem',
                                    background: 'rgba(0,0,0,0.2)',
                                    border: '1px solid var(--border-color)',
                                    color: 'var(--text-main)',
                                    borderRadius: '6px'
                                }}
                            />
                        </div>

                        <div style={{ marginBottom: '1.25rem' }}>
                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Rating (0-99)</label>
                            <input
                                type="number"
                                min="0"
                                max="99"
                                value={editRating}
                                onChange={(e) => setEditRating(Math.min(99, Math.max(0, parseInt(e.target.value) || 0)))}
                                style={{ 
                                    width: '100%', 
                                    padding: '0.75rem',
                                    background: 'rgba(0,0,0,0.2)',
                                    border: '1px solid var(--border-color)',
                                    color: 'var(--text-main)',
                                    borderRadius: '6px'
                                }}
                            />
                        </div>

                        <div style={{ display: 'flex', gap: '0.75rem' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => setEditingStadium(null)}
                                style={{ flex: 1 }}
                            >
                                Cancel
                            </button>
                            <button
                                className="btn"
                                onClick={handleSave}
                                disabled={saving}
                                style={{ flex: 1 }}
                            >
                                {saving ? 'Saving...' : 'Save'}
                            </button>
                        </div>
                    </div>
                </div>
            )}
        </div>
        )
    );
}
