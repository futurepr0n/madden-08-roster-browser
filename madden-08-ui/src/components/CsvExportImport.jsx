import React, { useState, useRef } from 'react';
import { csvApi } from '../api';

export function CsvExportImport({ tableName, onImportComplete }) {
    const [showImportModal, setShowImportModal] = useState(false);
    const [importFile, setImportFile] = useState(null);
    const [importPreview, setImportPreview] = useState(null);
    const [importOptions, setImportOptions] = useState({
        skipInvalidRows: false
    });
    const [importing, setImporting] = useState(false);
    const [importResult, setImportResult] = useState(null);
    const [error, setError] = useState(null);
    const fileInputRef = useRef(null);

    const handleExport = async () => {
        try {
            setError(null);
            const blob = await csvApi.exportCsv(tableName);
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = `${tableName}.csv`;
            document.body.appendChild(a);
            a.click();
            document.body.removeChild(a);
            URL.revokeObjectURL(url);
        } catch (err) {
            setError(err.message);
        }
    };

    const handleExportSchema = async () => {
        try {
            setError(null);
            const blob = await csvApi.getSchema(tableName);
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = `${tableName}_schema.csv`;
            document.body.appendChild(a);
            a.click();
            document.body.removeChild(a);
            URL.revokeObjectURL(url);
        } catch (err) {
            setError(err.message);
        }
    };

    const handleFileSelect = async (e) => {
        const file = e.target.files?.[0];
        if (!file) return;

        setImportFile(file);
        setImportResult(null);
        setError(null);

        // Preview/validate the file
        try {
            setImporting(true);
            const preview = await csvApi.previewImport(tableName, file);
            setImportPreview(preview);
        } catch (err) {
            setError(err.message);
            setImportPreview(null);
        } finally {
            setImporting(false);
        }
    };

    const handleImport = async () => {
        if (!importFile) return;

        try {
            setImporting(true);
            setError(null);
            const result = await csvApi.importCsv(tableName, importFile, importOptions);
            setImportResult(result);

            if (result.success && onImportComplete) {
                onImportComplete();
            }
        } catch (err) {
            setError(err.message);
        } finally {
            setImporting(false);
        }
    };

    const handleCloseModal = () => {
        setShowImportModal(false);
        setImportFile(null);
        setImportPreview(null);
        setImportResult(null);
        setError(null);
        if (fileInputRef.current) {
            fileInputRef.current.value = '';
        }
    };

    const openImportModal = () => {
        setShowImportModal(true);
        setImportFile(null);
        setImportPreview(null);
        setImportResult(null);
        setError(null);
    };

    return (
        <>
            {/* Export/Import Buttons */}
            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                <button
                    className="btn btn-secondary"
                    onClick={handleExport}
                    title="Export table data as CSV"
                    style={{ fontSize: '0.85rem', padding: '0.4rem 0.8rem' }}
                >
                    Export CSV
                </button>
                <button
                    className="btn btn-secondary"
                    onClick={handleExportSchema}
                    title="Export table schema only (empty template)"
                    style={{ fontSize: '0.85rem', padding: '0.4rem 0.8rem' }}
                >
                    Schema
                </button>
                <button
                    className="btn btn-primary"
                    onClick={openImportModal}
                    title="Import CSV to update records"
                    style={{ fontSize: '0.85rem', padding: '0.4rem 0.8rem' }}
                >
                    Import CSV
                </button>
            </div>

            {error && !showImportModal && (
                <div style={{ color: '#ff6b6b', fontSize: '0.85rem', marginTop: '0.5rem' }}>
                    {error}
                </div>
            )}

            {/* Import Modal */}
            {showImportModal && (
                <div
                    style={{
                        position: 'fixed',
                        top: 0,
                        left: 0,
                        right: 0,
                        bottom: 0,
                        background: 'rgba(0,0,0,0.7)',
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'center',
                        zIndex: 1000
                    }}
                    onClick={(e) => e.target === e.currentTarget && handleCloseModal()}
                >
                    <div
                        className="glass-panel"
                        style={{
                            maxWidth: '700px',
                            width: '90%',
                            maxHeight: '85vh',
                            overflow: 'auto',
                            padding: '1.5rem'
                        }}
                    >
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem' }}>
                            <h3 style={{ margin: 0 }}>Import CSV - {tableName}</h3>
                            <button
                                onClick={handleCloseModal}
                                style={{ background: 'none', border: 'none', color: 'white', fontSize: '1.5rem', cursor: 'pointer' }}
                            >
                                &times;
                            </button>
                        </div>

                        {/* File Upload */}
                        <div style={{ marginBottom: '1rem' }}>
                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>
                                Select CSV File
                            </label>
                            <input
                                ref={fileInputRef}
                                type="file"
                                accept=".csv"
                                onChange={handleFileSelect}
                                className="form-control"
                                style={{ width: '100%' }}
                            />
                            <div style={{ fontSize: '0.8rem', color: 'var(--text-muted)', marginTop: '0.25rem' }}>
                                CSV must have headers matching TDB field names (e.g., PGID, PFNA, PLNA)
                            </div>
                        </div>

                        {/* Loading State */}
                        {importing && (
                            <div style={{ textAlign: 'center', padding: '1rem', color: 'var(--text-muted)' }}>
                                {importResult ? 'Importing...' : 'Validating...'}
                            </div>
                        )}

                        {/* Error Display */}
                        {error && (
                            <div style={{
                                background: 'rgba(255, 107, 107, 0.1)',
                                border: '1px solid #ff6b6b',
                                borderRadius: '4px',
                                padding: '1rem',
                                marginBottom: '1rem',
                                color: '#ff6b6b'
                            }}>
                                {error}
                            </div>
                        )}

                        {/* Preview/Validation Results */}
                        {importPreview && !importResult && (
                            <div style={{ marginBottom: '1rem' }}>
                                <h4 style={{ marginBottom: '0.5rem' }}>Validation Results</h4>
                                <div style={{
                                    display: 'grid',
                                    gridTemplateColumns: 'repeat(3, 1fr)',
                                    gap: '1rem',
                                    marginBottom: '1rem'
                                }}>
                                    <div style={{
                                        background: 'rgba(0,0,0,0.2)',
                                        padding: '0.75rem',
                                        borderRadius: '4px',
                                        textAlign: 'center'
                                    }}>
                                        <div style={{ fontSize: '1.5rem', fontWeight: 'bold' }}>{importPreview.totalRows}</div>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Total Rows</div>
                                    </div>
                                    <div style={{
                                        background: 'rgba(76, 175, 80, 0.1)',
                                        padding: '0.75rem',
                                        borderRadius: '4px',
                                        textAlign: 'center'
                                    }}>
                                        <div style={{ fontSize: '1.5rem', fontWeight: 'bold', color: '#4caf50' }}>{importPreview.validRows}</div>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Valid</div>
                                    </div>
                                    <div style={{
                                        background: importPreview.invalidRows > 0 ? 'rgba(255, 107, 107, 0.1)' : 'rgba(0,0,0,0.2)',
                                        padding: '0.75rem',
                                        borderRadius: '4px',
                                        textAlign: 'center'
                                    }}>
                                        <div style={{
                                            fontSize: '1.5rem',
                                            fontWeight: 'bold',
                                            color: importPreview.invalidRows > 0 ? '#ff6b6b' : 'inherit'
                                        }}>
                                            {importPreview.invalidRows}
                                        </div>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Invalid</div>
                                    </div>
                                </div>

                                {/* Error Details */}
                                {importPreview.errors && importPreview.errors.length > 0 && (
                                    <div style={{
                                        maxHeight: '200px',
                                        overflow: 'auto',
                                        background: 'rgba(0,0,0,0.2)',
                                        borderRadius: '4px',
                                        padding: '0.75rem',
                                        marginBottom: '1rem'
                                    }}>
                                        <div style={{ fontWeight: 'bold', marginBottom: '0.5rem', color: '#ff6b6b' }}>
                                            Validation Errors ({importPreview.errors.length})
                                        </div>
                                        {importPreview.errors.slice(0, 20).map((err, i) => (
                                            <div key={i} style={{
                                                fontSize: '0.85rem',
                                                padding: '0.25rem 0',
                                                borderBottom: '1px solid rgba(255,255,255,0.1)'
                                            }}>
                                                <span style={{ color: 'var(--text-muted)' }}>
                                                    Row {err.rowNumber}
                                                    {err.field && ` - ${err.field}`}:
                                                </span>{' '}
                                                {err.error}
                                            </div>
                                        ))}
                                        {importPreview.errors.length > 20 && (
                                            <div style={{ color: 'var(--text-muted)', marginTop: '0.5rem', fontSize: '0.85rem' }}>
                                                ... and {importPreview.errors.length - 20} more errors
                                            </div>
                                        )}
                                    </div>
                                )}

                                {/* Import Options */}
                                {importPreview.invalidRows > 0 && (
                                    <div style={{ marginBottom: '1rem' }}>
                                        <label style={{
                                            display: 'flex',
                                            alignItems: 'center',
                                            gap: '0.5rem',
                                            cursor: 'pointer'
                                        }}>
                                            <input
                                                type="checkbox"
                                                checked={importOptions.skipInvalidRows}
                                                onChange={(e) => setImportOptions(prev => ({
                                                    ...prev,
                                                    skipInvalidRows: e.target.checked
                                                }))}
                                            />
                                            Skip invalid rows (import valid rows only)
                                        </label>
                                        <div style={{ fontSize: '0.8rem', color: 'var(--text-muted)', marginLeft: '1.5rem' }}>
                                            Default: Abort import if any row is invalid
                                        </div>
                                    </div>
                                )}

                                {/* Import Button */}
                                <div style={{ display: 'flex', gap: '1rem', justifyContent: 'flex-end' }}>
                                    <button
                                        className="btn btn-secondary"
                                        onClick={handleCloseModal}
                                    >
                                        Cancel
                                    </button>
                                    <button
                                        className="btn btn-primary"
                                        onClick={handleImport}
                                        disabled={importing || (importPreview.invalidRows > 0 && !importOptions.skipInvalidRows)}
                                    >
                                        {importPreview.validRows > 0
                                            ? `Import ${importPreview.validRows} Records`
                                            : 'No Valid Records'}
                                    </button>
                                </div>
                            </div>
                        )}

                        {/* Import Results */}
                        {importResult && (
                            <div>
                                <div style={{
                                    background: importResult.success ? 'rgba(76, 175, 80, 0.1)' : 'rgba(255, 107, 107, 0.1)',
                                    border: `1px solid ${importResult.success ? '#4caf50' : '#ff6b6b'}`,
                                    borderRadius: '4px',
                                    padding: '1rem',
                                    marginBottom: '1rem'
                                }}>
                                    <div style={{
                                        fontWeight: 'bold',
                                        color: importResult.success ? '#4caf50' : '#ff6b6b',
                                        marginBottom: '0.5rem'
                                    }}>
                                        {importResult.success ? 'Import Successful' : 'Import Failed'}
                                    </div>
                                    <div>{importResult.message}</div>
                                </div>

                                <div style={{
                                    display: 'grid',
                                    gridTemplateColumns: 'repeat(2, 1fr)',
                                    gap: '1rem',
                                    marginBottom: '1rem'
                                }}>
                                    <div style={{
                                        background: 'rgba(76, 175, 80, 0.1)',
                                        padding: '0.75rem',
                                        borderRadius: '4px',
                                        textAlign: 'center'
                                    }}>
                                        <div style={{ fontSize: '1.5rem', fontWeight: 'bold', color: '#4caf50' }}>
                                            {importResult.appliedRows}
                                        </div>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Applied</div>
                                    </div>
                                    <div style={{
                                        background: importResult.skippedRows > 0 ? 'rgba(255, 193, 7, 0.1)' : 'rgba(0,0,0,0.2)',
                                        padding: '0.75rem',
                                        borderRadius: '4px',
                                        textAlign: 'center'
                                    }}>
                                        <div style={{
                                            fontSize: '1.5rem',
                                            fontWeight: 'bold',
                                            color: importResult.skippedRows > 0 ? '#ffc107' : 'inherit'
                                        }}>
                                            {importResult.skippedRows}
                                        </div>
                                        <div style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>Skipped</div>
                                    </div>
                                </div>

                                <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                                    <button
                                        className="btn btn-primary"
                                        onClick={handleCloseModal}
                                    >
                                        Close
                                    </button>
                                </div>
                            </div>
                        )}
                    </div>
                </div>
            )}
        </>
    );
}
