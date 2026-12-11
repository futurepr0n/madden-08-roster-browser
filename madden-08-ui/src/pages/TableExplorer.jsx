import React, { useState, useEffect, useCallback } from 'react';
import { useNavigate } from 'react-router-dom';
import { explorerApi } from '../api';
import { CsvExportImport } from '../components/CsvExportImport';

export function TableExplorer({ currentFile, currentPlaybookFile, onFileLoaded }) {
    const [tables, setTables] = useState([]);
    const [selectedTable, setSelectedTable] = useState(null);
    const [records, setRecords] = useState([]);
    const [schema, setSchema] = useState(null);
    const [loading, setLoading] = useState(false);
    const [saving, setSaving] = useState(false);
    const [error, setError] = useState(null);
    const [pendingChanges, setPendingChanges] = useState({}); // { "recordIndex:fieldName": newValue }
    const [editingCell, setEditingCell] = useState(null); // { recordIndex, fieldName }
    const [editValue, setEditValue] = useState('');
    const [sourceInfo, setSourceInfo] = useState({ sourceFile: null, sourceType: 'none' });
    const [filterText, setFilterText] = useState('');
    const [currentPage, setCurrentPage] = useState(0);
    const [pageSize, setPageSize] = useState(100);
    const navigate = useNavigate();

    // Load tables when component mounts or currentFile changes
    useEffect(() => {
        loadTables();
    }, [currentFile]);

    const loadTables = async () => {
        try {
            setLoading(true);
            setError(null);
            const data = await explorerApi.getTables();
            setTables(data.tables || []);
            setSourceInfo({
                sourceFile: data.sourceFile || null,
                sourceType: data.sourceType || 'none'
            });
        } catch (err) {
            if (err.message?.includes('No file') || err.message?.includes('404')) {
                setTables([]);
                setSourceInfo({ sourceFile: null, sourceType: 'none' });
                setError(null);
            } else {
                setError(err.message);
            }
        } finally {
            setLoading(false);
        }
    };

    const loadTableData = async (tableName) => {
        try {
            setLoading(true);
            setError(null);

            // Load records (required)
            const recordsData = await explorerApi.getRecords(tableName);
            setRecords(recordsData.records || []);

            // Load schema (optional - for field type info)
            try {
                const schemaData = await explorerApi.getSchema(tableName);
                setSchema(schemaData);
            } catch {
                // Schema endpoint may not be available on older server versions
                setSchema(null);
            }

            setPendingChanges({});
            setEditingCell(null);
        } catch (err) {
            setError(err.message);
        } finally {
            setLoading(false);
        }
    };

    const handleTableSelect = async (e) => {
        const value = e.target.value;
        setSelectedTable(value);
        setFilterText('');
        setCurrentPage(0);
        if (!value) {
            setRecords([]);
            setSchema(null);
            setPendingChanges({});
            return;
        }
        await loadTableData(value);
    };

    const handleCellClick = (recordIndex, fieldName, currentValue) => {
        // Check if there's a pending change for this cell
        const key = `${recordIndex}:${fieldName}`;
        const value = pendingChanges[key] !== undefined ? pendingChanges[key] : currentValue;
        setEditingCell({ recordIndex, fieldName });
        setEditValue(String(value ?? ''));
    };

    const handleCellBlur = () => {
        if (!editingCell) return;

        const { recordIndex, fieldName } = editingCell;
        const key = `${recordIndex}:${fieldName}`;
        const originalValue = records[recordIndex]?.[fieldName];

        // Check if value actually changed
        const newValue = editValue.trim();
        const originalStr = String(originalValue ?? '');

        if (newValue !== originalStr) {
            // Mark as changed
            setPendingChanges(prev => ({
                ...prev,
                [key]: newValue
            }));
        } else if (pendingChanges[key] !== undefined) {
            // Value reverted to original, remove from pending
            setPendingChanges(prev => {
                const next = { ...prev };
                delete next[key];
                return next;
            });
        }

        setEditingCell(null);
    };

    const handleKeyDown = (e) => {
        if (e.key === 'Enter') {
            handleCellBlur();
        } else if (e.key === 'Escape') {
            setEditingCell(null);
        } else if (e.key === 'Tab') {
            e.preventDefault();
            handleCellBlur();
            // Move to next cell
            if (editingCell && records.length > 0) {
                const fieldNames = Object.keys(records[0]);
                const currentFieldIndex = fieldNames.indexOf(editingCell.fieldName);
                let nextFieldIndex = currentFieldIndex + 1;
                let nextRecordIndex = editingCell.recordIndex;

                if (nextFieldIndex >= fieldNames.length) {
                    nextFieldIndex = 0;
                    nextRecordIndex++;
                }

                if (nextRecordIndex < records.length) {
                    const nextFieldName = fieldNames[nextFieldIndex];
                    const nextValue = records[nextRecordIndex][nextFieldName];
                    setTimeout(() => {
                        handleCellClick(nextRecordIndex, nextFieldName, nextValue);
                    }, 0);
                }
            }
        }
    };

    const handleSaveChanges = async () => {
        if (Object.keys(pendingChanges).length === 0) return;

        try {
            setSaving(true);
            setError(null);

            // Apply each change
            for (const [key, value] of Object.entries(pendingChanges)) {
                const [recordIndex, fieldName] = key.split(':');
                await explorerApi.updateField(selectedTable, parseInt(recordIndex), fieldName, value);
            }

            // Save the file
            await explorerApi.save();

            // Reload the table data
            await loadTableData(selectedTable);

        } catch (err) {
            setError(`Save failed: ${err.message}`);
        } finally {
            setSaving(false);
        }
    };

    const handleDiscardChanges = () => {
        setPendingChanges({});
        setEditingCell(null);
    };

    const getCellValue = (recordIndex, fieldName) => {
        const key = `${recordIndex}:${fieldName}`;
        if (pendingChanges[key] !== undefined) {
            return pendingChanges[key];
        }
        return records[recordIndex]?.[fieldName];
    };

    const isCellModified = (recordIndex, fieldName) => {
        const key = `${recordIndex}:${fieldName}`;
        return pendingChanges[key] !== undefined;
    };

    const handleLoadFileClick = () => {
        navigate('/load');
    };

    const getFieldType = (fieldName) => {
        if (!schema?.fields) return 'unknown';
        const field = schema.fields.find(f => f.name === fieldName);
        return field?.fieldType || 'unknown';
    };

    const FIELD_DESCRIPTIONS = {
        'PGID': 'Player ID Number',
        'PGSL': 'Player Grass Sleeves',
        'PTSL': 'Player Turf Sleeves',
        'PSTM': 'Player Stamina',
        'POID': 'Player Original ID#',
        'PSKI': 'Player Skin Color',
        'PTAL': 'Player Tatoo Left',
        'PTAR': 'Player Tatoo Right',
        'PFNA': 'Player First Name',
        'PLNA': 'Player Last Name',
        'PPOS': 'Player Position',
        'TGID': 'Team ID',
        'POVR': 'Player Overall Rating'
    };

    // Derive a user-friendly display name for the source file
    const getSourceDisplayName = () => {
        if (sourceInfo.sourceType === 'none') return null;
        // Prefer the frontend's originalName (user-uploaded name) over session filename
        if (sourceInfo.sourceType === 'roster' && currentFile?.originalName) {
            return currentFile.originalName;
        }
        if (sourceInfo.sourceType === 'playbook' && currentPlaybookFile?.originalName) {
            return currentPlaybookFile.originalName;
        }
        // Fallback: strip hash-based session suffixes from the backend filename
        if (sourceInfo.sourceFile) {
            return sourceInfo.sourceFile
                .replace(/_edit(\.\w+)$/, '$1')
                .replace(/_orig(\.\w+)$/, '$1')
                .replace(/_playground(\.\w+)$/, '$1');
        }
        return null;
    };

    const sourceDisplayName = getSourceDisplayName();
    const hasFile = currentFile || currentPlaybookFile || tables.length > 0;
    const pendingCount = Object.keys(pendingChanges).length;

    // Filter records by search text (matches any field value)
    const filteredRecords = React.useMemo(() => {
        if (!filterText.trim() || records.length === 0) return records;
        const query = filterText.toLowerCase();
        return records.filter((row, idx) => {
            // Always match record index
            if (String(idx).includes(query)) return true;
            return Object.values(row).some(v =>
                String(v ?? '').toLowerCase().includes(query)
            );
        });
    }, [records, filterText]);

    // Pagination
    const totalFiltered = filteredRecords.length;
    const totalPages = Math.max(1, Math.ceil(totalFiltered / pageSize));
    const safePage = Math.min(currentPage, totalPages - 1);
    const pageStart = safePage * pageSize;
    const pageEnd = Math.min(pageStart + pageSize, totalFiltered);
    const pageRecords = filteredRecords.slice(pageStart, pageEnd);

    // Map filtered index back to original record index for editing
    const getOriginalIndex = (filteredIdx) => {
        const row = filteredRecords[pageStart + filteredIdx];
        return records.indexOf(row);
    };

    return (
        <div className="glass-panel" style={{ height: '100%', display: 'flex', flexDirection: 'column', gap: '1rem', padding: '1rem' }}>
            {/* Header */}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', borderBottom: '1px solid var(--glass-border)', paddingBottom: '1rem', flexWrap: 'wrap', gap: '0.5rem' }}>
                <div>
                    <h2 style={{ margin: 0 }}>Table Explorer</h2>
                    {currentFile && (
                        <div style={{ fontSize: '0.8rem', color: 'var(--text-muted)', marginTop: '0.25rem' }}>
                            File: {currentFile.originalName || 'Loaded file'}
                        </div>
                    )}
                </div>

                <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center', flexWrap: 'wrap' }}>
                    <button
                        className="btn btn-secondary"
                        onClick={handleLoadFileClick}
                    >
                        {hasFile ? 'Switch File' : 'Load File'}
                    </button>

                    {hasFile && (
                        <select
                            value={selectedTable || ''}
                            onChange={handleTableSelect}
                            className="form-control"
                            style={{ minWidth: '180px' }}
                        >
                            <option value="">Select a Table...</option>
                            {tables.map(t => (
                                <option key={t.name} value={t.name}>
                                    {t.name} ({t.recordCount})
                                </option>
                            ))}
                        </select>
                    )}

                    {selectedTable && (
                        <CsvExportImport
                            tableName={selectedTable}
                            onImportComplete={() => loadTableData(selectedTable)}
                        />
                    )}
                </div>
            </div>

            {/* File Source Indicator */}
            {sourceDisplayName && tables.length > 0 && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.5rem 0.75rem',
                    background: sourceInfo.sourceType === 'playbook'
                        ? 'rgba(59, 130, 246, 0.1)'
                        : 'rgba(34, 197, 94, 0.1)',
                    border: `1px solid ${sourceInfo.sourceType === 'playbook'
                        ? 'rgba(59, 130, 246, 0.3)'
                        : 'rgba(34, 197, 94, 0.3)'}`,
                    borderRadius: '6px',
                    fontSize: '0.85rem'
                }}>
                    <span style={{
                        color: 'var(--text-muted)',
                        fontSize: '0.75rem',
                        textTransform: 'uppercase',
                        letterSpacing: '0.05em',
                        fontWeight: '500'
                    }}>
                        Source:
                    </span>
                    <span style={{ fontWeight: '600' }}>{sourceDisplayName}</span>
                    <span style={{
                        fontSize: '0.7rem',
                        padding: '0.125rem 0.375rem',
                        borderRadius: '3px',
                        fontWeight: '600',
                        background: sourceInfo.sourceType === 'playbook'
                            ? 'rgba(59, 130, 246, 0.2)'
                            : 'rgba(34, 197, 94, 0.2)',
                        color: sourceInfo.sourceType === 'playbook'
                            ? '#60a5fa'
                            : '#4ade80'
                    }}>
                        {sourceInfo.sourceType === 'playbook' ? 'Playbook' : 'Roster'}
                    </span>
                </div>
            )}

            {/* Pending Changes Bar */}
            {pendingCount > 0 && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'space-between',
                    background: 'rgba(255, 193, 7, 0.15)',
                    border: '1px solid rgba(255, 193, 7, 0.5)',
                    borderRadius: '4px',
                    padding: '0.75rem 1rem'
                }}>
                    <span style={{ color: '#ffc107' }}>
                        {pendingCount} unsaved change{pendingCount !== 1 ? 's' : ''}
                    </span>
                    <div style={{ display: 'flex', gap: '0.5rem' }}>
                        <button
                            className="btn btn-secondary"
                            onClick={handleDiscardChanges}
                            disabled={saving}
                            style={{ fontSize: '0.85rem', padding: '0.4rem 0.8rem' }}
                        >
                            Discard
                        </button>
                        <button
                            className="btn btn-primary"
                            onClick={handleSaveChanges}
                            disabled={saving}
                            style={{ fontSize: '0.85rem', padding: '0.4rem 0.8rem' }}
                        >
                            {saving ? 'Saving...' : 'Save Changes'}
                        </button>
                    </div>
                </div>
            )}

            {error && (
                <div style={{ color: '#ff6b6b', background: 'rgba(255, 107, 107, 0.1)', padding: '1rem', borderRadius: '4px' }}>
                    Error: {error}
                </div>
            )}

            {/* Table Content */}
            <div style={{ flex: 1, overflow: 'auto', background: 'rgba(0,0,0,0.2)', borderRadius: '8px', padding: '1rem' }}>
                {loading ? (
                    <div style={{ textAlign: 'center', padding: '2rem' }}>Loading data...</div>
                ) : !hasFile ? (
                    <div style={{ textAlign: 'center', color: 'var(--text-muted)', paddingTop: '4rem' }}>
                        <div style={{ marginBottom: '1rem', fontSize: '1.1rem' }}>No file loaded</div>
                        <p style={{ marginBottom: '1.5rem', fontSize: '0.9rem' }}>
                            Load a roster (.ros), franchise (.fra), or playbook (.db) file to explore its tables.
                        </p>
                        <button
                            className="btn btn-primary"
                            onClick={handleLoadFileClick}
                        >
                            Load File
                        </button>
                        <div style={{ marginTop: '2rem', fontSize: '0.85rem', color: 'var(--text-muted)' }}>
                            <p>For .dat archives (GAMEDATA.dat, ART files), use the:</p>
                            <button
                                className="btn btn-secondary"
                                style={{ marginTop: '0.5rem' }}
                                onClick={() => navigate('/terf')}
                            >
                                TERF Explorer
                            </button>
                        </div>
                    </div>
                ) : records.length > 0 ? (
                    <div style={{ overflowX: 'auto', display: 'flex', flexDirection: 'column', height: '100%' }}>
                        {/* Filter + Pagination Controls */}
                        <div style={{
                            display: 'flex', justifyContent: 'space-between', alignItems: 'center',
                            marginBottom: '0.5rem', gap: '0.75rem', flexWrap: 'wrap'
                        }}>
                            <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', flex: 1, minWidth: '200px' }}>
                                <input
                                    type="text"
                                    placeholder={`Filter ${records.length} records...`}
                                    value={filterText}
                                    onChange={e => { setFilterText(e.target.value); setCurrentPage(0); }}
                                    style={{
                                        flex: 1,
                                        padding: '0.4rem 0.75rem',
                                        background: 'rgba(255,255,255,0.05)',
                                        border: '1px solid var(--glass-border)',
                                        borderRadius: '4px',
                                        color: 'inherit',
                                        fontSize: '0.85rem',
                                        maxWidth: '300px'
                                    }}
                                />
                                {filterText && (
                                    <span style={{ fontSize: '0.8rem', color: 'var(--text-muted)', whiteSpace: 'nowrap' }}>
                                        {totalFiltered} match{totalFiltered !== 1 ? 'es' : ''}
                                    </span>
                                )}
                            </div>
                            <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', fontSize: '0.8rem' }}>
                                <span style={{ color: 'var(--text-muted)', whiteSpace: 'nowrap' }}>
                                    {pageStart + 1}-{pageEnd} of {totalFiltered}
                                </span>
                                <button className="btn btn-secondary" disabled={safePage === 0}
                                    onClick={() => setCurrentPage(0)}
                                    style={{ padding: '0.2rem 0.4rem', fontSize: '0.75rem' }}>
                                    First
                                </button>
                                <button className="btn btn-secondary" disabled={safePage === 0}
                                    onClick={() => setCurrentPage(p => Math.max(0, p - 1))}
                                    style={{ padding: '0.2rem 0.5rem', fontSize: '0.75rem' }}>
                                    Prev
                                </button>
                                <span style={{ color: 'var(--text-muted)' }}>
                                    {safePage + 1}/{totalPages}
                                </span>
                                <button className="btn btn-secondary" disabled={safePage >= totalPages - 1}
                                    onClick={() => setCurrentPage(p => Math.min(totalPages - 1, p + 1))}
                                    style={{ padding: '0.2rem 0.5rem', fontSize: '0.75rem' }}>
                                    Next
                                </button>
                                <button className="btn btn-secondary" disabled={safePage >= totalPages - 1}
                                    onClick={() => setCurrentPage(totalPages - 1)}
                                    style={{ padding: '0.2rem 0.4rem', fontSize: '0.75rem' }}>
                                    Last
                                </button>
                                <select
                                    value={pageSize}
                                    onChange={e => { setPageSize(Number(e.target.value)); setCurrentPage(0); }}
                                    style={{
                                        padding: '0.2rem 0.3rem',
                                        background: 'rgba(255,255,255,0.05)',
                                        border: '1px solid var(--glass-border)',
                                        borderRadius: '3px',
                                        color: 'inherit',
                                        fontSize: '0.8rem'
                                    }}
                                >
                                    <option value={50}>50/pg</option>
                                    <option value={100}>100/pg</option>
                                    <option value={250}>250/pg</option>
                                    <option value={500}>500/pg</option>
                                </select>
                            </div>
                        </div>
                        <div style={{ fontSize: '0.75rem', color: 'var(--text-muted)', marginBottom: '0.35rem' }}>
                            Click any cell to edit. Enter to confirm, Escape to cancel, Tab to advance.
                        </div>
                        <div style={{ flex: 1, overflow: 'auto' }}>
                        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.9rem' }}>
                            <thead>
                                <tr>
                                    <th style={{
                                        textAlign: 'center',
                                        padding: '8px',
                                        borderBottom: '1px solid var(--glass-border)',
                                        color: 'var(--text-muted)',
                                        width: '50px',
                                        fontSize: '0.8rem',
                                        position: 'sticky', top: 0, background: 'var(--surface-color)', zIndex: 1
                                    }}>
                                        #
                                    </th>
                                    {Object.keys(records[0]).map(key => (
                                        <th
                                            key={key}
                                            style={{
                                                textAlign: 'left',
                                                padding: '8px',
                                                borderBottom: '1px solid var(--glass-border)',
                                                color: 'var(--accent-color)',
                                                minWidth: '80px',
                                                cursor: FIELD_DESCRIPTIONS[key] ? 'help' : 'default',
                                                position: 'sticky', top: 0, background: 'var(--surface-color)', zIndex: 1
                                            }}
                                            title={FIELD_DESCRIPTIONS[key] || `Type: ${getFieldType(key)}`}
                                        >
                                            {key}
                                        </th>
                                    ))}
                                </tr>
                            </thead>
                            <tbody>
                                {pageRecords.map((row, pageIdx) => {
                                    const recordIndex = getOriginalIndex(pageIdx);
                                    return (
                                    <tr key={recordIndex} style={{ borderBottom: '1px solid rgba(255,255,255,0.05)' }}>
                                        <td style={{
                                            padding: '4px 8px',
                                            textAlign: 'center',
                                            color: 'var(--text-muted)',
                                            fontSize: '0.8rem'
                                        }}>
                                            {recordIndex}
                                        </td>
                                        {Object.keys(row).map((fieldName) => {
                                            const isEditing = editingCell?.recordIndex === recordIndex && editingCell?.fieldName === fieldName;
                                            const isModified = isCellModified(recordIndex, fieldName);
                                            const cellValue = getCellValue(recordIndex, fieldName);

                                            return (
                                                <td
                                                    key={fieldName}
                                                    onClick={() => !isEditing && handleCellClick(recordIndex, fieldName, row[fieldName])}
                                                    style={{
                                                        padding: isEditing ? '2px' : '4px 8px',
                                                        cursor: 'pointer',
                                                        background: isModified ? 'rgba(255, 193, 7, 0.15)' : 'transparent',
                                                        borderLeft: isModified ? '2px solid #ffc107' : '2px solid transparent',
                                                        minWidth: '60px'
                                                    }}
                                                >
                                                    {isEditing ? (
                                                        <input
                                                            type="text"
                                                            value={editValue}
                                                            onChange={(e) => setEditValue(e.target.value)}
                                                            onBlur={handleCellBlur}
                                                            onKeyDown={handleKeyDown}
                                                            autoFocus
                                                            style={{
                                                                width: '100%',
                                                                padding: '4px 6px',
                                                                border: '1px solid var(--accent-color)',
                                                                borderRadius: '2px',
                                                                background: 'rgba(0,0,0,0.3)',
                                                                color: 'white',
                                                                fontSize: '0.9rem',
                                                                outline: 'none'
                                                            }}
                                                        />
                                                    ) : (
                                                        <span style={{ color: isModified ? '#ffc107' : 'inherit' }}>
                                                            {typeof cellValue === 'object' ? JSON.stringify(cellValue) : cellValue}
                                                        </span>
                                                    )}
                                                </td>
                                            );
                                        })}
                                    </tr>
                                    );
                                })}
                            </tbody>
                        </table>
                        </div>
                    </div>
                ) : (
                    <div style={{ textAlign: 'center', color: 'var(--text-muted)', paddingTop: '4rem' }}>
                        {tables.length > 0
                            ? 'Select a table to view and edit records.'
                            : 'No tables found in the loaded file.'}
                    </div>
                )}
            </div>

            {/* Footer with record count */}
            {records.length > 0 && (
                <div style={{
                    borderTop: '1px solid var(--glass-border)',
                    paddingTop: '0.5rem',
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    fontSize: '0.85rem',
                    color: 'var(--text-muted)'
                }}>
                    <span>
                        {filterText ? `${totalFiltered} of ${records.length} records` : `${records.length} records`}
                    </span>
                    {schema && (
                        <span>{schema.fields?.length || 0} fields</span>
                    )}
                </div>
            )}
        </div>
    );
}
