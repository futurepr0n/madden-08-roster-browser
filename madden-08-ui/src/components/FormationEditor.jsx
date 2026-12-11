import React, { useState, useEffect, useMemo } from 'react';
import { playbookApi } from '../api';

// Position mapping for display
const EPOS_TO_POSITION = {
    0: 'QB', 1: 'HB', 2: 'FB', 3: 'WR', 4: 'WR', 5: 'TE',
    6: 'LT', 7: 'LG', 8: 'C', 9: 'RG', 10: 'RT',
    13: 'FB', 15: 'TE', 16: 'WR', 17: 'WR', 20: 'HB'
};

/**
 * FormationEditor - Edit formation positions and reassign plays
 *
 * Features:
 * - View all positions in a formation
 * - Edit X/Y coordinates for each slot
 * - Duplicate formation (when supported)
 * - Reassign plays to different formations
 */
export function FormationEditor({ entryIndex, playbookData, onUpdate, onClose }) {
    const [formations, setFormations] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);

    const [selectedFormation, setSelectedFormation] = useState(null);
    const [editedPositions, setEditedPositions] = useState([]);
    const [hasChanges, setHasChanges] = useState(false);

    const [saving, setSaving] = useState(false);
    const [message, setMessage] = useState(null);

    // Duplicate form state
    const [showDuplicateForm, setShowDuplicateForm] = useState(false);
    const [newFormationName, setNewFormationName] = useState('');

    // Reassign plays state
    const [showReassignForm, setShowReassignForm] = useState(false);
    const [selectedPlays, setSelectedPlays] = useState(new Set());
    const [reassignTarget, setReassignTarget] = useState(null);

    useEffect(() => {
        loadFormations();
    }, [entryIndex]);

    const loadFormations = async () => {
        setLoading(true);
        setError(null);
        try {
            // Positions belong to formation *sets* ("Shotgun - 4WR"), not families ("Shotgun").
            // formationId keeps the family id (duplicate/reassign/play filter); setlId identifies the set.
            const data = await playbookApi.getFormationSets(entryIndex);
            const sets = (data.families || []).flatMap(f => (f.sets || []).map(st => ({
                ...st,
                formationId: f.formationId,
                familyName: f.name,
                name: `${f.name} — ${st.name}`
            })));
            setFormations(sets);
            if (sets.length > 0) {
                selectFormation(sets[0]);
            }
        } catch (err) {
            setError(err.message || 'Failed to load formations');
        } finally {
            setLoading(false);
        }
    };

    const selectFormation = (formation) => {
        setSelectedFormation(formation);
        setEditedPositions(formation.positions.map(p => ({ ...p })));
        setHasChanges(false);
        setSelectedPlays(new Set());
    };

    // Handle position change
    const handlePositionChange = (slot, field, value) => {
        setEditedPositions(prev => prev.map(p =>
            p.slot === slot ? { ...p, [field]: parseInt(value) || 0 } : p
        ));
        setHasChanges(true);
    };

    // Save position changes
    const handleSavePositions = async () => {
        if (!selectedFormation || !hasChanges) return;

        setSaving(true);
        try {
            const positions = editedPositions.map(p => ({
                slot: p.slot,
                x: p.x,
                y: p.y
            }));

            const result = await playbookApi.updateSetPositions(entryIndex, selectedFormation.setlId, positions);
            setMessage({ type: 'success', text: result.message || 'Positions updated successfully' });
            setHasChanges(false);
            onUpdate?.();
        } catch (err) {
            setMessage({ type: 'error', text: err.response?.data?.error || err.message });
        } finally {
            setSaving(false);
        }
    };

    // Reset positions to original
    const handleResetPositions = () => {
        if (selectedFormation) {
            setEditedPositions(selectedFormation.positions.map(p => ({ ...p })));
            setHasChanges(false);
        }
    };

    // Duplicate formation (placeholder - currently not supported)
    const handleDuplicate = async () => {
        if (!selectedFormation || !newFormationName.trim()) return;

        setSaving(true);
        try {
            const result = await playbookApi.duplicateFormation(
                entryIndex,
                selectedFormation.formationId,
                newFormationName.trim()
            );

            if (result.success) {
                setMessage({ type: 'success', text: `Created formation "${newFormationName}"` });
                setShowDuplicateForm(false);
                setNewFormationName('');
                loadFormations();
                onUpdate?.();
            } else {
                setMessage({ type: 'error', text: result.error || 'Failed to duplicate' });
            }
        } catch (err) {
            setMessage({ type: 'error', text: err.message });
        } finally {
            setSaving(false);
        }
    };

    // Get plays using current formation
    const playsUsingFormation = useMemo(() => {
        if (!playbookData?.plays || !selectedFormation) return [];
        // raw PLYL records: a play lines up in exactly one set (SETL)
        return playbookData.plays.filter(p => (p.SETL ?? p.setl) === selectedFormation.setlId);
    }, [playbookData, selectedFormation]);

    // Handle play selection for reassignment
    const togglePlaySelection = (playId) => {
        setSelectedPlays(prev => {
            const next = new Set(prev);
            if (next.has(playId)) {
                next.delete(playId);
            } else {
                next.add(playId);
            }
            return next;
        });
    };

    // Reassign selected plays
    const handleReassignPlays = async () => {
        if (selectedPlays.size === 0 || reassignTarget === null) return;

        setSaving(true);
        try {
            const playIds = Array.from(selectedPlays);
            await playbookApi.reassignPlays(entryIndex, playIds, reassignTarget);
            setMessage({ type: 'success', text: `Reassigned ${playIds.length} play(s)` });
            setShowReassignForm(false);
            setSelectedPlays(new Set());
            setReassignTarget(null);
            onUpdate?.();
        } catch (err) {
            setMessage({ type: 'error', text: err.message });
        } finally {
            setSaving(false);
        }
    };

    // Auto-clear messages
    useEffect(() => {
        if (message) {
            const timer = setTimeout(() => setMessage(null), 5000);
            return () => clearTimeout(timer);
        }
    }, [message]);

    if (loading) {
        return (
            <div style={{ padding: '1rem', textAlign: 'center' }}>
                <p>Loading formations...</p>
            </div>
        );
    }

    if (error) {
        return (
            <div style={{ padding: '1rem', textAlign: 'center' }}>
                <p style={{ color: 'var(--error-color)' }}>Error: {error}</p>
                <button className="btn btn-secondary" onClick={loadFormations}>Retry</button>
            </div>
        );
    }

    return (
        <div style={{
            background: 'var(--surface-color)',
            borderRadius: '8px',
            border: '1px solid var(--glass-border)',
            overflow: 'hidden',
            display: 'flex',
            flexDirection: 'column',
            height: '100%'
        }}>
            {/* Header */}
            <div style={{
                padding: '1rem',
                borderBottom: '1px solid var(--glass-border)',
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center'
            }}>
                <h3 style={{ margin: 0 }}>Formation Editor</h3>
                {onClose && (
                    <button
                        onClick={onClose}
                        style={{
                            background: 'none',
                            border: 'none',
                            color: 'var(--text-muted)',
                            cursor: 'pointer',
                            fontSize: '1.5rem',
                            lineHeight: 1
                        }}
                    >
                        x
                    </button>
                )}
            </div>

            {/* Message Banner */}
            {message && (
                <div style={{
                    padding: '0.5rem 1rem',
                    background: message.type === 'success'
                        ? 'rgba(34, 197, 94, 0.2)'
                        : 'rgba(239, 68, 68, 0.2)',
                    color: message.type === 'success' ? '#22c55e' : '#ef4444',
                    fontSize: '0.85rem'
                }}>
                    {message.text}
                </div>
            )}

            <div style={{ flex: 1, overflow: 'hidden', display: 'flex' }}>
                {/* Formation List */}
                <div style={{
                    width: '200px',
                    borderRight: '1px solid var(--glass-border)',
                    overflow: 'auto'
                }}>
                    <div style={{ padding: '0.5rem', borderBottom: '1px solid var(--glass-border)', fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                        {formations.length} Formation sets
                    </div>
                    {formations.map(fm => (
                        <div
                            key={fm.setlId}
                            onClick={() => selectFormation(fm)}
                            style={{
                                padding: '0.5rem 0.75rem',
                                cursor: 'pointer',
                                borderBottom: '1px solid var(--glass-border)',
                                background: selectedFormation?.setlId === fm.setlId
                                    ? 'var(--accent-color-dim)'
                                    : 'transparent'
                            }}
                        >
                            <div style={{ fontWeight: '500' }}>{fm.name}</div>
                            <div style={{ fontSize: '0.75rem', color: 'var(--text-muted)' }}>
                                {fm.playCount} plays | set {fm.setlId}
                            </div>
                        </div>
                    ))}
                </div>

                {/* Formation Details */}
                <div style={{ flex: 1, overflow: 'auto', padding: '1rem' }}>
                    {selectedFormation ? (
                        <>
                            {/* Formation Header */}
                            <div style={{ marginBottom: '1rem', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                                <div>
                                    <h4 style={{ margin: '0 0 0.25rem' }}>{selectedFormation.name}</h4>
                                    <span style={{ fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                                        ID: {selectedFormation.formationId} | Type: {selectedFormation.type} | {selectedFormation.playCount} plays
                                    </span>
                                </div>
                                <div style={{ display: 'flex', gap: '0.5rem' }}>
                                    <button
                                        className="btn btn-secondary"
                                        onClick={() => setShowDuplicateForm(true)}
                                        style={{ fontSize: '0.8rem' }}
                                    >
                                        Duplicate...
                                    </button>
                                </div>
                            </div>

                            {/* Position Table */}
                            <div style={{ marginBottom: '1rem' }}>
                                <h5 style={{ margin: '0 0 0.5rem' }}>Player Positions</h5>
                                <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
                                    <thead>
                                        <tr>
                                            <th style={thStyle}>Slot</th>
                                            <th style={thStyle}>Position</th>
                                            <th style={thStyle}>X</th>
                                            <th style={thStyle}>Y</th>
                                        </tr>
                                    </thead>
                                    <tbody>
                                        {editedPositions.map(pos => (
                                            <tr key={pos.slot} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                                                <td style={tdStyle}>{pos.slot}</td>
                                                <td style={tdStyle}>{EPOS_TO_POSITION[pos.epos] || `E${pos.epos}`}</td>
                                                <td style={tdStyle}>
                                                    <input
                                                        type="number"
                                                        value={pos.x}
                                                        onChange={(e) => handlePositionChange(pos.slot, 'x', e.target.value)}
                                                        style={inputStyle}
                                                    />
                                                </td>
                                                <td style={tdStyle}>
                                                    <input
                                                        type="number"
                                                        value={pos.y}
                                                        onChange={(e) => handlePositionChange(pos.slot, 'y', e.target.value)}
                                                        style={inputStyle}
                                                    />
                                                </td>
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>

                                {hasChanges && (
                                    <div style={{ marginTop: '0.75rem', display: 'flex', gap: '0.5rem' }}>
                                        <button
                                            className="btn btn-primary"
                                            onClick={handleSavePositions}
                                            disabled={saving}
                                        >
                                            {saving ? 'Saving...' : 'Save Position Changes'}
                                        </button>
                                        <button
                                            className="btn btn-secondary"
                                            onClick={handleResetPositions}
                                            disabled={saving}
                                        >
                                            Reset
                                        </button>
                                    </div>
                                )}
                            </div>

                            {/* Plays Using Formation */}
                            <div>
                                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.5rem' }}>
                                    <h5 style={{ margin: 0 }}>Plays Using This Formation ({playsUsingFormation.length})</h5>
                                    {selectedPlays.size > 0 && (
                                        <button
                                            className="btn btn-secondary"
                                            onClick={() => setShowReassignForm(true)}
                                            style={{ fontSize: '0.8rem' }}
                                        >
                                            Reassign {selectedPlays.size} Selected...
                                        </button>
                                    )}
                                </div>

                                {playsUsingFormation.length > 0 ? (
                                    <div style={{
                                        maxHeight: '200px',
                                        overflow: 'auto',
                                        border: '1px solid var(--glass-border)',
                                        borderRadius: '4px'
                                    }}>
                                        {playsUsingFormation.map(play => (
                                            <div
                                                key={play.playId}
                                                onClick={() => togglePlaySelection(play.playId)}
                                                style={{
                                                    padding: '0.5rem 0.75rem',
                                                    cursor: 'pointer',
                                                    borderBottom: '1px solid var(--glass-border)',
                                                    display: 'flex',
                                                    alignItems: 'center',
                                                    gap: '0.5rem',
                                                    background: selectedPlays.has(play.playId)
                                                        ? 'rgba(59, 130, 246, 0.2)'
                                                        : 'transparent'
                                                }}
                                            >
                                                <input
                                                    type="checkbox"
                                                    checked={selectedPlays.has(play.playId)}
                                                    onChange={() => togglePlaySelection(play.playId)}
                                                />
                                                <span>{play.name}</span>
                                                <span style={{ fontSize: '0.75rem', color: 'var(--text-muted)' }}>
                                                    ID: {play.playId}
                                                </span>
                                            </div>
                                        ))}
                                    </div>
                                ) : (
                                    <p style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>
                                        No plays use this formation.
                                    </p>
                                )}
                            </div>
                        </>
                    ) : (
                        <p style={{ color: 'var(--text-muted)' }}>Select a formation to edit.</p>
                    )}
                </div>
            </div>

            {/* Duplicate Modal */}
            {showDuplicateForm && (
                <div style={modalOverlayStyle}>
                    <div style={modalStyle}>
                        <h4 style={{ margin: '0 0 1rem' }}>Duplicate Formation</h4>
                        <p style={{ marginBottom: '0.5rem', color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                            Create a copy of "{selectedFormation?.name}" with a new name:
                        </p>
                        <input
                            type="text"
                            value={newFormationName}
                            onChange={(e) => setNewFormationName(e.target.value)}
                            placeholder="New formation name..."
                            style={{
                                width: '100%',
                                padding: '0.5rem',
                                borderRadius: '4px',
                                border: '1px solid var(--glass-border)',
                                background: 'var(--bg-color)',
                                color: 'var(--text-color)',
                                marginBottom: '1rem'
                            }}
                        />
                        <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => {
                                    setShowDuplicateForm(false);
                                    setNewFormationName('');
                                }}
                            >
                                Cancel
                            </button>
                            <button
                                className="btn btn-primary"
                                onClick={handleDuplicate}
                                disabled={!newFormationName.trim() || saving}
                            >
                                {saving ? 'Creating...' : 'Duplicate'}
                            </button>
                        </div>
                    </div>
                </div>
            )}

            {/* Reassign Modal */}
            {showReassignForm && (
                <div style={modalOverlayStyle}>
                    <div style={modalStyle}>
                        <h4 style={{ margin: '0 0 1rem' }}>Reassign Plays</h4>
                        <p style={{ marginBottom: '0.5rem', color: 'var(--text-muted)', fontSize: '0.9rem' }}>
                            Move {selectedPlays.size} selected play(s) to a different formation:
                        </p>
                        <select
                            value={reassignTarget ?? ''}
                            onChange={(e) => setReassignTarget(e.target.value ? parseInt(e.target.value) : null)}
                            style={{
                                width: '100%',
                                padding: '0.5rem',
                                borderRadius: '4px',
                                border: '1px solid var(--glass-border)',
                                background: 'var(--bg-color)',
                                color: 'var(--text-color)',
                                marginBottom: '1rem'
                            }}
                        >
                            <option value="">Select target formation...</option>
                            {formations
                                .filter(fm => fm.formationId !== selectedFormation?.formationId)
                                .map(fm => (
                                    <option key={fm.formationId} value={fm.formationId}>
                                        {fm.name} (ID: {fm.formationId})
                                    </option>
                                ))}
                        </select>
                        <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end' }}>
                            <button
                                className="btn btn-secondary"
                                onClick={() => {
                                    setShowReassignForm(false);
                                    setReassignTarget(null);
                                }}
                            >
                                Cancel
                            </button>
                            <button
                                className="btn btn-primary"
                                onClick={handleReassignPlays}
                                disabled={reassignTarget === null || saving}
                            >
                                {saving ? 'Reassigning...' : 'Reassign'}
                            </button>
                        </div>
                    </div>
                </div>
            )}
        </div>
    );
}

// Styles
const thStyle = {
    padding: '0.5rem',
    textAlign: 'left',
    fontWeight: '600',
    borderBottom: '1px solid var(--glass-border)',
    background: 'var(--bg-color)'
};

const tdStyle = {
    padding: '0.25rem 0.5rem'
};

const inputStyle = {
    width: '60px',
    padding: '0.25rem',
    borderRadius: '4px',
    border: '1px solid var(--glass-border)',
    background: 'var(--bg-color)',
    color: 'var(--text-color)',
    fontSize: '0.85rem'
};

const modalOverlayStyle = {
    position: 'fixed',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
    background: 'rgba(0, 0, 0, 0.7)',
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    zIndex: 1000
};

const modalStyle = {
    background: 'var(--surface-color)',
    borderRadius: '8px',
    padding: '1.5rem',
    maxWidth: '400px',
    width: '90%',
    border: '1px solid var(--glass-border)'
};

export default FormationEditor;
