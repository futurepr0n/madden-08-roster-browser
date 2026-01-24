import React, { useState } from 'react';
import RawBitmapViewer from './RawBitmapViewer';

const LogoExplorer = () => {
    const [file, setFile] = useState(null);
    const [logos, setLogos] = useState([]);
    const [uploading, setUploading] = useState(false);
    const [error, setError] = useState('');

    const handleFileChange = (e) => {
        const selectedFile = e.target.files[0];
        console.log('File selected:', selectedFile);
        console.log('File name:', selectedFile?.name);
        console.log('File type:', selectedFile?.type);
        setFile(selectedFile);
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
            setLogos(logosData.logos);
        } catch (err) {
            console.error(err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    };

    const handleLoadLocal = async () => {
        console.log('Loading local file...');
        setUploading(true);
        setError('');

        try {
            const exploreRes = await fetch('/api/files/explore/local');

            console.log('Response status:', exploreRes.status);
            console.log('Response ok:', exploreRes.ok);

            if (!exploreRes.ok) {
                const text = await exploreRes.text();
                console.error('Load failed:', text);
                throw new Error(`Load failed: ${text}`);
            }

            const data = await exploreRes.json();
            console.log('API response:', data);

            console.log(`Loaded ${data.ValidImages} valid logos from ${data.TotalFound} total entries`);

            setLogos(data.logos || []);
        } catch (err) {
            console.error('Error loading local file:', err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    };

    const [selectedIndex, setSelectedIndex] = useState(null);

    const handleSelect = (index) => {
        setSelectedIndex(index);
    };

    const handleNext = () => {
        if (selectedIndex !== null && selectedIndex < logos.length - 1) {
            setSelectedIndex(selectedIndex + 1);
        }
    };

    const handlePrev = () => {
        if (selectedIndex !== null && selectedIndex > 0) {
            setSelectedIndex(selectedIndex - 1);
        }
    };

    return (
        <div style={{ padding: '20px', display: 'flex', flexDirection: 'column', height: '100vh' }}>
            <h1>Logo Explorer (UIS_LIB_TEAM_LOGOS.dat)</h1>

            {/* Top Bar: Upload */}
            <div style={{ padding: '10px', borderBottom: '1px solid #ccc', marginBottom: '10px' }}>
                <input type="file" onChange={handleFileChange} accept=".dat,.DAT" style={{ marginRight: '10px' }} />
                <button onClick={handleUpload} disabled={!file || uploading}>
                    {uploading ? 'Processing...' : 'Upload & Explore'}
                </button>
                <button onClick={handleLoadLocal} disabled={uploading}>
                    Load Local File
                </button>
                {error && <span style={{ color: 'red', marginLeft: '10px' }}>{error}</span>}
                {logos.length > 0 && <span style={{ marginLeft: '20px' }}>Found {logos.length} logos</span>}
            </div>

            {/* Main Content Area */}
            <div style={{ display: 'flex', flex: 1, overflow: 'hidden' }}>

                {/* Left: Grid List */}
                {logos.length > 0 && (
                    <div style={{ width: '350px', overflowY: 'auto', borderRight: '1px solid #ccc', paddingRight: '10px' }}>
                        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(100px, 1fr))', gap: '10px' }}>
                            {logos.map((logo, idx) => (
                                <div
                                    key={logo.index}
                                    onClick={() => handleSelect(idx)}
                                    style={{
                                        border: selectedIndex === idx ? '2px solid blue' : '1px solid #eee',
                                        padding: '5px',
                                        cursor: 'pointer',
                                        backgroundColor: selectedIndex === idx ? '#f0f8ff' : 'white'
                                    }}
                                >
                                    <div style={{ fontSize: '10px', color: '#666' }}>#{logo.index} ({logo.width}x{logo.height})</div>
                                    <div style={{ fontSize: '9px', fontFamily: 'monospace', overflow: 'hidden', whiteSpace: 'nowrap' }}>
                                        {logo.format}
                                    </div>
                                    {logo.pngBase64 ? (
                                        <img
                                            src={`data:image/png;base64,${logo.pngBase64}`}
                                            alt={`Logo #${logo.index}`}
                                            style={{ width: '60px', height: '60px', objectFit: 'contain', marginTop: '5px' }}
                                        />
                                    ) : (
                                        <div style={{ height: '60px', background: '#eee', display: 'flex', alignItems: 'center', justifyContent: 'center', fontSize: '10px', color: '#999' }}>
                                            {logo.isValid ? 'No Preview' : 'Invalid'}
                                        </div>
                                    )}
                                </div>
                            ))}
                        </div>
                    </div>
                )}

                {/* Right: Detail View */}
                <div style={{ flex: 1, padding: '20px', overflowY: 'auto' }}>
                    {selectedIndex !== null && logos[selectedIndex] ? (
                        <div>
                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '20px' }}>
                                <button onClick={handlePrev} disabled={selectedIndex === 0}>&larr; Prev</button>
                                <h2>Item #{logos[selectedIndex].index}</h2>
                                <button onClick={handleNext} disabled={selectedIndex === logos.length - 1}>Next &rarr;</button>
                            </div>

                            <div style={{ background: '#f5f5f5', padding: '15px', borderRadius: '5px', marginBottom: '20px' }}>
                                <h4>Image Info</h4>
                                <div><strong>Format:</strong> {logos[selectedIndex].format}</div>
                                <div><strong>Dimensions:</strong> {logos[selectedIndex].width} x {logos[selectedIndex].height}</div>
                                <div><strong>Size:</strong> {logos[selectedIndex].size} bytes</div>
                                <div>
                                    <strong>Status:</strong>
                                    <span style={{ color: logos[selectedIndex].isValid ? 'green' : 'red' }}>
                                        {logos[selectedIndex].isValid ? ' Valid' : ' Invalid'}
                                    </span>
                                </div>
                                {logos[selectedIndex].errorMessage && (
                                    <div style={{ color: 'red', fontSize: '12px' }}>
                                        <strong>Error:</strong> {logos[selectedIndex].errorMessage}
                                    </div>
                                )}
                            </div>

                            {logos[selectedIndex].pngBase64 ? (
                                <div style={{ border: '1px solid #ccc', padding: '10px' }}>
                                    <h3>Logo Preview</h3>
                                    <img
                                        src={`data:image/png;base64,${logos[selectedIndex].pngBase64}`}
                                        alt={`Logo #${logos[selectedIndex].index}`}
                                        style={{ maxWidth: '100%', height: 'auto', imageRendering: 'pixelated' }}
                                    />
                                </div>
                            ) : (
                                <div style={{ border: '1px solid #ccc', padding: '10px' }}>
                                    <h3>Raw Bitmap Viewer</h3>
                                    <p>Could not convert to PNG. Use the controls below to inspect the raw pixel data.</p>
                                    <RawBitmapViewer base64Data={logos[selectedIndex].rawBase64} />
                                </div>
                            )}
                        </div>
                    ) : (
                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', height: '100%', color: '#999' }}>
                            Select an item from the list to view details
                        </div>
                    )}
                </div>
            </div>
        </div>
    );
};

export default LogoExplorer;
