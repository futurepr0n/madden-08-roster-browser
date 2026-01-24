import React, { useState } from 'react';
import RawBitmapViewer from './RawBitmapViewer';

const LogoExplorer = () => {
    const [file, setFile] = useState(null);
    const [logos, setLogos] = useState([]);
    const [uploading, setUploading] = useState(false);
    const [error, setError] = useState('');

    const handleFileChange = (e) => {
        setFile(e.target.files[0]);
        setError('');
        setLogos([]);
    };

    const handleUpload = async () => {
        if (!file) {
            setError('Please select a file first.');
            return;
        }

        setUploading(true);
        setError('');

        const formData = new FormData();
        formData.append('file', file);

        try {
            // 1. Upload the file
            const uploadRes = await fetch('/api/files/upload', {
                method: 'POST',
                body: formData,
            });

            if (!uploadRes.ok) {
                const text = await uploadRes.text();
                throw new Error(`Upload failed: ${text}`);
            }

            const uploadData = await uploadRes.json();

            // 2. Fetch extracted logos
            const exploreRes = await fetch(`/api/files/explore/logos?fileName=${uploadData.fileName}`);

            if (!exploreRes.ok) {
                const text = await exploreRes.text();
                throw new Error(`Extraction failed: ${text}`);
            }

            const logosData = await exploreRes.json();
            setLogos(logosData);
        } catch (err) {
            console.error(err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    };

    return (
        <div style={{ padding: '20px' }}>
            <h1>Logo Explorer (UIS_LIB_TEAM_LOGOS.dat)</h1>

            <div style={{ marginBottom: '20px', padding: '20px', border: '1px solid #ccc', borderRadius: '8px' }}>
                <h3>Upload File</h3>
                <input
                    type="file"
                    onChange={handleFileChange}
                    accept=".dat"
                    style={{ marginRight: '10px' }}
                />
                <button
                    onClick={handleUpload}
                    disabled={!file || uploading}
                    style={{ padding: '8px 16px', cursor: 'pointer' }}
                >
                    {uploading ? 'Processing...' : 'Upload & Explore'}
                </button>
                {error && <div style={{ color: 'red', marginTop: '10px' }}>{error}</div>}
            </div>

            {logos.length > 0 && (
                <div>
                    <h3>Extracted Logos ({logos.length})</h3>
                    <div style={{
                        display: 'grid',
                        gridTemplateColumns: 'repeat(auto-fill, minmax(150px, 1fr))',
                        gap: '20px'
                    }}>
                        {logos.map((logo) => (
                            <div key={logo.index} style={{ border: '1px solid #eee', padding: '10px', textAlign: 'center' }}>
                                <div style={{ marginBottom: '5px', fontSize: '12px', color: '#666' }}>
                                    Index: {logo.index} | Size: {logo.size}b
                                </div>
                                <div style={{ marginBottom: '5px', fontSize: '10px', fontFamily: 'monospace', color: '#333', background: '#e0e0e0', padding: '2px' }}>
                                    Hex: {logo.headerHex}
                                </div>
                                {/* Attempt to display as PNG/BMP - often these are raw textures but sometimes standard headers exist */}
                                <img
                                    src={`data:image/png;base64,${logo.base64}`}
                                    alt={`Logo ${logo.index}`}
                                    style={{ maxWidth: '100%', maxHeight: '150px', background: '#f0f0f0' }}
                                    onError={(e) => {
                                        e.target.style.display = 'none';
                                        e.target.nextSibling.style.display = 'block';
                                    }}
                                />
                                <div style={{ display: 'none', color: '#999', fontSize: '12px' }}>
                                    [Image render failed - Raw Data]
                                </div>
                            </div>
                        ))}
                    </div>
                </div>
            )}

            {logos.length > 0 && (
                <div style={{ marginTop: '30px', borderTop: '2px solid #ccc', paddingTop: '20px' }}>
                    <h2>Deep Analysis: Raw Viewer</h2>
                    <p>Select a logo index above to visualize its raw data here (not yet implemented: selection)</p>
                    {logos[0] && (
                        <div>
                            <h3>Viewing Index 0 (First Item)</h3>
                            <RawBitmapViewer base64Data={logos[0].base64} />
                        </div>
                    )}
                </div>
            )}
        </div>
    );
};

export default LogoExplorer;
