import React, { useState } from 'react';

const ImageEditor = () => {
    const [mode, setMode] = useState('view');
    const [selectedFile, setSelectedFile] = useState(null);
    const [originalImage, setOriginalImage] = useState(null);
    const [processedData, setProcessedData] = useState(null);
    const [uploading, setUploading] = useState(false);
    const [error, setError] = useState('');

    const handleFileChange = (e) => {
        const file = e.target.files[0];
        if (file) {
            setSelectedFile(file);
            setError('');
            // Show preview of the original image
            const reader = new FileReader();
            reader.onload = (event) => {
                setOriginalImage(event.target.result);
            };
            reader.readAsDataURL(file);
        }
    };

    const handleUpload = async () => {
        if (!selectedFile) {
            setError('Please select a file first.');
            return;
        }

        setUploading(true);
        setError('');
        try {
            // Step 1: Upload the file
            const formData = new FormData();
            formData.append('file', selectedFile);

            const uploadRes = await fetch('/api/ImageEdit/upload', {
                method: 'POST',
                body: formData
            });

            if (!uploadRes.ok) {
                const text = await uploadRes.text();
                throw new Error(`Upload failed: ${text}`);
            }

            const uploadData = await uploadRes.json();
            console.log('Upload result:', uploadData);

            // Step 2: Process the image
            const processRes = await fetch('/api/ImageEdit/process', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    pngPath: uploadData.fileName,
                    mipmapLevels: 3
                })
            });

            if (!processRes.ok) {
                const text = await processRes.text();
                throw new Error(`Processing failed: ${text}`);
            }

            const processData = await processRes.json();
            console.log('Process result:', processData);

            setProcessedData(processData);
            setMode('edit');
        } catch (err) {
            console.error('Error:', err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    };

    const handleDownloadMMAP = () => {
        if (!processedData?.mmapData) {
            setError('No processed data to download');
            return;
        }

        // Convert base64 to blob and download
        const byteCharacters = atob(processedData.mmapData);
        const byteNumbers = new Array(byteCharacters.length);
        for (let i = 0; i < byteCharacters.length; i++) {
            byteNumbers[i] = byteCharacters.charCodeAt(i);
        }
        const byteArray = new Uint8Array(byteNumbers);
        const blob = new Blob([byteArray], { type: 'application/octet-stream' });

        const link = document.createElement('a');
        link.href = URL.createObjectURL(blob);
        link.download = `${selectedFile.name.replace('.png', '.mmap')}`;
        link.click();
        URL.revokeObjectURL(link.href);
    };

    const handleDownloadDDS = () => {
        if (!processedData?.ddsData) {
            setError('No processed data to download');
            return;
        }

        const byteCharacters = atob(processedData.ddsData);
        const byteNumbers = new Array(byteCharacters.length);
        for (let i = 0; i < byteCharacters.length; i++) {
            byteNumbers[i] = byteCharacters.charCodeAt(i);
        }
        const byteArray = new Uint8Array(byteNumbers);
        const blob = new Blob([byteArray], { type: 'application/octet-stream' });

        const link = document.createElement('a');
        link.href = URL.createObjectURL(blob);
        link.download = `${selectedFile.name.replace('.png', '.dds')}`;
        link.click();
        URL.revokeObjectURL(link.href);
    };

    const formatFileSize = (bytes) => {
        if (bytes < 1024) return `${bytes} B`;
        if (bytes < 1048576) return `${(bytes / 1024).toFixed(2)} KB`;
        return `${(bytes / 1048576).toFixed(2)} MB`;
    };

    return (
        <div style={{ padding: '20px', maxWidth: '1000px', margin: '0 auto' }}>
            <h2>Image Editor - PNG to MMAP Converter</h2>

            <div style={{ marginBottom: '20px', padding: '15px', backgroundColor: '#f5f5f5', borderRadius: '5px' }}>
                <label style={{ display: 'block', marginBottom: '10px' }}>
                    <strong>Step 1:</strong> Select PNG Image
                </label>
                <input
                    type="file"
                    accept=".png,.PNG"
                    onChange={handleFileChange}
                    style={{ marginBottom: '10px' }}
                />
                {selectedFile && (
                    <div style={{ fontSize: '12px', color: '#666' }}>
                        Selected: {selectedFile.name} ({formatFileSize(selectedFile.size)})
                    </div>
                )}
            </div>

            <div style={{ marginBottom: '20px' }}>
                <button
                    onClick={handleUpload}
                    disabled={uploading || !selectedFile}
                    style={{ padding: '10px 20px', marginRight: '10px', cursor: uploading || !selectedFile ? 'not-allowed' : 'pointer' }}
                >
                    {uploading ? 'Processing...' : 'Upload & Process Image'}
                </button>
                {error && (
                    <div style={{ color: 'red', marginTop: '10px', padding: '10px', backgroundColor: '#ffe0e0', borderRadius: '5px' }}>
                        {error}
                    </div>
                )}
            </div>

            <div style={{ display: 'flex', gap: '20px' }}>
                {/* Original Image */}
                {originalImage && (
                    <div style={{ flex: 1, border: '1px solid #ccc', padding: '15px', borderRadius: '5px' }}>
                        <h3>Original PNG</h3>
                        <img
                            src={originalImage}
                            alt="Original"
                            style={{ maxWidth: '100%', maxHeight: '300px', objectFit: 'contain', display: 'block', margin: '10px auto', imageRendering: 'pixelated' }}
                        />
                    </div>
                )}

                {/* Processed Data */}
                {processedData && (
                    <div style={{ flex: 1, border: '1px solid #ccc', padding: '15px', borderRadius: '5px' }}>
                        <h3>Processed Result</h3>
                        <div style={{ marginBottom: '15px', fontSize: '14px' }}>
                            <div><strong>Dimensions:</strong> {processedData.width} x {processedData.height}</div>
                            <div><strong>Mipmap Levels:</strong> {processedData.mipmapCount}</div>
                            <div><strong>Palette Size:</strong> 256 colors (1024 bytes)</div>
                            <div><strong>DDS Size:</strong> {formatFileSize(atob(processedData.ddsData).length)}</div>
                            <div><strong>MMAP Size:</strong> {formatFileSize(atob(processedData.mmapData).length)}</div>
                        </div>
                        <div style={{ display: 'flex', gap: '10px' }}>
                            <button
                                onClick={handleDownloadDDS}
                                style={{ padding: '8px 16px' }}
                            >
                                Download DDS
                            </button>
                            <button
                                onClick={handleDownloadMMAP}
                                style={{ padding: '8px 16px' }}
                            >
                                Download MMAP
                            </button>
                        </div>
                    </div>
                )}
            </div>

            <div style={{ marginTop: '30px', fontSize: '12px', color: '#666', padding: '15px', backgroundColor: '#f9f9f9', borderRadius: '5px' }}>
                <p><strong>How it works:</strong></p>
                <ol>
                    <li>Upload a PNG image (any size, will be quantized to 256 colors)</li>
                    <li>The server converts PNG to P8 (paletted) DDS format</li>
                    <li>DDS is then converted to MMAP format (Madden 08's texture format)</li>
                    <li>Download the MMAP file to replace textures in .dat files</li>
                </ol>
                <p style={{ marginTop: '10px' }}><strong>Note:</strong> For best results, use images with dimensions that match existing textures (e.g., 64x64, 128x128, 256x256).</p>
            </div>
        </div>
    );
};

export default ImageEditor;
