import React, { useState } from 'react';
import { explorerApi } from '../api';

export function FileLoader({ onFileOpened }) {
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState(null);

    const handleFileUpload = async (e) => {
        const file = e.target.files[0];
        if (!file) return;

        // Validation
        const MAX_SIZE = 10 * 1024 * 1024; // 10MB
        const ALLOWED_EXTS = ['.ros', '.fra', '.db', '.net'];
        const fileExt = file.name.substring(file.name.lastIndexOf('.')).toLowerCase();

        if (file.size > MAX_SIZE) {
            setError(`File is too large (${(file.size / 1024 / 1024).toFixed(2)}MB). Max size is 10MB.`);
            return;
        }

        if (!ALLOWED_EXTS.includes(fileExt)) {
            setError(`Invalid file type. Allowed: ${ALLOWED_EXTS.join(', ')}`);
            return;
        }

        setLoading(true);
        setError(null);
        try {
            const result = await explorerApi.upload(file);
            onFileOpened(result);
        } catch (err) {
            setError(err.message);
        } finally {
            setLoading(false);
        }
    };

    return (
        <div className="glass-panel" style={{ padding: '2rem', maxWidth: '500px', margin: '4rem auto', textAlign: 'center' }}>
            <h2 style={{ fontSize: '1.5rem', fontWeight: 'bold', marginBottom: '1.5rem' }}>Upload Madden 08 File</h2>
            <p style={{ color: 'var(--text-muted)', marginBottom: '1rem' }}>Support for .ROS, .FRA, and .DB files.</p>
            {error && <div style={{ color: 'var(--error-color)', fontSize: '0.9rem', marginBottom: '1rem' }}>{error}</div>}

            <label className="btn" style={{ padding: '1rem 2rem', cursor: 'pointer', display: 'inline-block' }}>
                {loading ? 'Uploading...' : 'Click to Upload File'}
                <input
                    type="file"
                    onChange={handleFileUpload}
                    accept=".ros,.fra,.db,.net"
                    style={{ display: 'none' }}
                    disabled={loading}
                />
            </label>
            <p style={{ marginTop: '1rem', fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                Files are safe. The original is preserved, and edits are made on a session copy.
            </p>
        </div>
    );
}
