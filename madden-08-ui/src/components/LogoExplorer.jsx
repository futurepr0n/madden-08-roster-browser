import React, { useState, useRef, useEffect, useCallback } from 'react';
import RawBitmapViewer from './RawBitmapViewer';

const LogoExplorer = () => {
    const [file, setFile] = useState(null);
    const [logos, setLogos] = useState([]);
    const [uploading, setUploading] = useState(false);
    const [error, setError] = useState('');
    const [fileType, setFileType] = useState('logos');
    const [fileTypeName, setFileTypeName] = useState('Team Logos');
    const [currentDatFile, setCurrentDatFile] = useState('');
    const [selectedIndex, setSelectedIndex] = useState(null);

    // Edit mode state
    const [replacementFile, setReplacementFile] = useState(null);
    const [replacementPreview, setReplacementPreview] = useState(null);
    const [replacementDimensions, setReplacementDimensions] = useState({ width: 0, height: 0 });
    const [replacing, setReplacing] = useState(false);
    const [replaceSuccess, setReplaceSuccess] = useState(null);
    const [viewingEdited, setViewingEdited] = useState(false);
    const [editedFileExists, setEditedFileExists] = useState(false);
    const replaceFileInputRef = useRef(null);

    // Resize/crop options
    const [resizeMode, setResizeMode] = useState('fit'); // 'none', 'fit', 'crop'
    const [cropX, setCropX] = useState(0);
    const [cropY, setCropY] = useState(0);
    const [isDragging, setIsDragging] = useState(false);
    const [dragStart, setDragStart] = useState({ x: 0, y: 0 });
    const cropContainerRef = useRef(null);

    const FILE_TYPES = [
        { value: 'logos', name: 'Team Logos (UIS_LIB_TEAM_LOGOS.dat)', endpoint: '/api/files/explore/local', datFile: 'UIS_LIB_TEAM_LOGOS.dat' },
        { value: 'fieldart', name: 'Field Art (FIELDART.dat)', endpoint: '/api/files/explore/fieldart', datFile: 'FIELDART.dat' },
        { value: 'uniforms', name: 'Uniforms (UNIFORMS.dat)', endpoint: '/api/files/explore/uniforms', datFile: 'UNIFORMS.dat' },
        { value: 'logo-slivers', name: 'Logo Slivers (UIS_LIB_LOGO_SLIVERS.dat)', endpoint: '/api/files/explore/logo-slivers', datFile: 'UIS_LIB_LOGO_SLIVERS.dat' },
        { value: 'fe-backgrounds', name: 'FE Backgrounds (UIS_LIB_FE_BACKGROUNDS.dat)', endpoint: '/api/files/explore/fe-backgrounds', datFile: 'UIS_LIB_FE_BACKGROUNDS.dat' },
        { value: 'team-fonts', name: 'Team Fonts (UIS_LIB_TEAM_FONTS.dat)', endpoint: '/api/files/explore/team-fonts', datFile: 'UIS_LIB_TEAM_FONTS.dat' }
    ];

    const handleFileChange = (e) => {
        const selectedFile = e.target.files[0];
        setFile(selectedFile);
        setError('');
        setLogos([]);
        setReplaceSuccess(null);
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
            const uploadRes = await fetch('/api/files/upload', {
                method: 'POST',
                body: formData,
            });

            if (!uploadRes.ok) {
                const text = await uploadRes.text();
                throw new Error(`Upload failed: ${text}`);
            }

            const uploadData = await uploadRes.json();
            setCurrentDatFile(uploadData.fileName);

            const exploreRes = await fetch(`/api/files/explore/logos?fileName=${uploadData.fileName}`);

            if (!exploreRes.ok) {
                const text = await exploreRes.text();
                throw new Error(`Extraction failed: ${text}`);
            }

            const logosData = await exploreRes.json();
            setLogos(logosData.entries || logosData.logos || []);
        } catch (err) {
            console.error(err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    };

    const handleLoadLocal = async (loadEdited = false) => {
        console.log(`Loading local file: ${fileType}, edited: ${loadEdited}`);
        setUploading(true);
        setError('');
        setReplaceSuccess(null);

        try {
            const selectedType = FILE_TYPES.find(f => f.value === fileType);
            if (!selectedType) {
                throw new Error('Invalid file type selected');
            }

            setCurrentDatFile(selectedType.datFile);

            // Determine endpoint based on whether we're loading edited version
            let endpoint = selectedType.endpoint;
            if (loadEdited) {
                endpoint = `/api/files/explore/edited/${selectedType.datFile}`;
            }

            const exploreRes = await fetch(endpoint);

            if (!exploreRes.ok) {
                const text = await exploreRes.text();
                console.error('Load failed:', text);
                throw new Error(`Load failed: ${text}`);
            }

            const data = await exploreRes.json();
            console.log('API response:', data);

            setFileTypeName(data.fileType || selectedType.name);
            setLogos(data.entries || data.logos || []);
            setViewingEdited(loadEdited);

            // Check if edited file exists
            checkEditStatus(selectedType.datFile);
        } catch (err) {
            console.error('Error loading local file:', err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    };

    const checkEditStatus = async (datFile) => {
        try {
            const res = await fetch(`/api/files/edit-status/${datFile}`);
            if (res.ok) {
                const data = await res.json();
                setEditedFileExists(data.editedExists);
            }
        } catch (err) {
            console.error('Error checking edit status:', err);
        }
    };

    const handleSelect = (index) => {
        setSelectedIndex(index);
        setReplacementFile(null);
        setReplaceSuccess(null);
    };

    const handleNext = () => {
        if (selectedIndex !== null && selectedIndex < logos.length - 1) {
            setSelectedIndex(selectedIndex + 1);
            setReplacementFile(null);
            setReplaceSuccess(null);
        }
    };

    const handlePrev = () => {
        if (selectedIndex !== null && selectedIndex > 0) {
            setSelectedIndex(selectedIndex - 1);
            setReplacementFile(null);
            setReplaceSuccess(null);
        }
    };

    const handleReplacementFileChange = (e) => {
        const file = e.target.files[0];
        if (file) {
            setReplacementFile(file);
            setReplaceSuccess(null);
            setCropX(0);
            setCropY(0);

            // Create preview and get dimensions
            const reader = new FileReader();
            reader.onload = (event) => {
                const img = new Image();
                img.onload = () => {
                    setReplacementDimensions({ width: img.width, height: img.height });
                    setReplacementPreview(event.target.result);
                };
                img.src = event.target.result;
            };
            reader.readAsDataURL(file);
        } else {
            setReplacementPreview(null);
            setReplacementDimensions({ width: 0, height: 0 });
        }
    };

    // Get the target dimensions (from selected image)
    const getTargetDimensions = () => {
        if (selectedIndex !== null && logos[selectedIndex]) {
            return {
                width: logos[selectedIndex].width,
                height: logos[selectedIndex].height
            };
        }
        return { width: 64, height: 64 };
    };

    // Crop drag handlers
    const handleMouseDown = useCallback((e) => {
        if (resizeMode !== 'crop' || !cropContainerRef.current) return;

        const rect = cropContainerRef.current.getBoundingClientRect();
        setIsDragging(true);
        setDragStart({
            x: e.clientX - rect.left - cropX,
            y: e.clientY - rect.top - cropY
        });
        e.preventDefault();
    }, [resizeMode, cropX, cropY]);

    const handleMouseMove = useCallback((e) => {
        if (!isDragging || !cropContainerRef.current) return;

        const rect = cropContainerRef.current.getBoundingClientRect();
        const target = getTargetDimensions();
        const maxX = Math.max(0, replacementDimensions.width - target.width);
        const maxY = Math.max(0, replacementDimensions.height - target.height);

        let newX = e.clientX - rect.left - dragStart.x;
        let newY = e.clientY - rect.top - dragStart.y;

        // Clamp to valid range
        newX = Math.max(0, Math.min(newX, maxX));
        newY = Math.max(0, Math.min(newY, maxY));

        setCropX(Math.round(newX));
        setCropY(Math.round(newY));
    }, [isDragging, dragStart, replacementDimensions, getTargetDimensions]);

    const handleMouseUp = useCallback(() => {
        setIsDragging(false);
    }, []);

    // Add global mouse event listeners for drag
    useEffect(() => {
        if (isDragging) {
            document.addEventListener('mousemove', handleMouseMove);
            document.addEventListener('mouseup', handleMouseUp);
            return () => {
                document.removeEventListener('mousemove', handleMouseMove);
                document.removeEventListener('mouseup', handleMouseUp);
            };
        }
    }, [isDragging, handleMouseMove, handleMouseUp]);

    const handleReplaceImage = async () => {
        if (!replacementFile || selectedIndex === null || !currentDatFile) {
            setError('Please select a replacement PNG file.');
            return;
        }

        const selectedLogo = logos[selectedIndex];
        if (!selectedLogo) {
            setError('No image selected.');
            return;
        }

        setReplacing(true);
        setError('');
        setReplaceSuccess(null);

        try {
            const formData = new FormData();
            formData.append('datFileName', currentDatFile);
            formData.append('entryIndex', selectedLogo.index.toString());
            formData.append('mipmapLevels', '3');
            formData.append('pngFile', replacementFile);
            formData.append('resizeMode', resizeMode);

            // Add target dimensions for fit mode
            if (resizeMode === 'fit') {
                formData.append('targetWidth', selectedLogo.width.toString());
                formData.append('targetHeight', selectedLogo.height.toString());
            }

            // Add crop parameters for crop mode
            if (resizeMode === 'crop') {
                formData.append('cropX', cropX.toString());
                formData.append('cropY', cropY.toString());
                formData.append('cropWidth', selectedLogo.width.toString());
                formData.append('cropHeight', selectedLogo.height.toString());
            }

            const res = await fetch('/api/files/replace-image', {
                method: 'POST',
                body: formData,
            });

            if (!res.ok) {
                const text = await res.text();
                throw new Error(`Replace failed: ${text}`);
            }

            const data = await res.json();
            console.log('Replace result:', data);

            setReplaceSuccess({
                message: data.message,
                editedFile: data.editedFile,
                originalSize: data.originalSize,
                newSize: data.newSize,
                originalDimensions: data.originalDimensions,
                newDimensions: data.newDimensions,
                resizeMode: data.resizeMode
            });

            setEditedFileExists(true);

            // Clear the file input and preview
            setReplacementFile(null);
            setReplacementPreview(null);
            setReplacementDimensions({ width: 0, height: 0 });
            if (replaceFileInputRef.current) {
                replaceFileInputRef.current.value = '';
            }
        } catch (err) {
            console.error('Error replacing image:', err);
            setError(err.message);
        } finally {
            setReplacing(false);
        }
    };

    const formatFileSize = (bytes) => {
        if (bytes < 1024) return `${bytes} B`;
        if (bytes < 1048576) return `${(bytes / 1024).toFixed(2)} KB`;
        return `${(bytes / 1048576).toFixed(2)} MB`;
    };

    // Download the edited file
    const handleDownloadEdited = async () => {
        if (!currentDatFile) return;

        try {
            const editedFileName = currentDatFile.replace('.dat', '_edit.dat').replace('.DAT', '_edit.DAT');
            const response = await fetch(`/api/files/download/${editedFileName}`);

            if (!response.ok) {
                throw new Error('Download failed');
            }

            const blob = await response.blob();
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = editedFileName;
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);
        } catch (err) {
            console.error('Download error:', err);
            setError('Failed to download edited file');
        }
    };

    // Download the original file
    const handleDownloadOriginal = async () => {
        if (!currentDatFile) return;

        try {
            const response = await fetch(`/api/files/download/${currentDatFile}`);

            if (!response.ok) {
                throw new Error('Download failed');
            }

            const blob = await response.blob();
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = currentDatFile;
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);
        } catch (err) {
            console.error('Download error:', err);
            setError('Failed to download file');
        }
    };

    return (
        <div style={{ padding: '20px', display: 'flex', flexDirection: 'column', height: '100vh' }}>
            <h1>DAT File Explorer - {fileTypeName} {viewingEdited && <span style={{ color: 'orange' }}>(Edited)</span>}</h1>

            {/* Top Bar: Upload */}
            <div style={{ padding: '10px', borderBottom: '1px solid #ccc', marginBottom: '10px' }}>
                <label style={{ marginRight: '10px' }}>
                    File Type:
                    <select
                        value={fileType}
                        onChange={(e) => {
                            setFileType(e.target.value);
                            setLogos([]);
                            setSelectedIndex(null);
                            setError('');
                            setReplaceSuccess(null);
                            setViewingEdited(false);
                            setEditedFileExists(false);
                        }}
                        disabled={uploading || replacing}
                        style={{ marginLeft: '5px', padding: '5px' }}
                    >
                        {FILE_TYPES.map(type => (
                            <option key={type.value} value={type.value}>
                                {type.name}
                            </option>
                        ))}
                    </select>
                </label>
                <input type="file" onChange={handleFileChange} accept=".dat,.DAT" style={{ marginRight: '10px' }} />
                <button onClick={handleUpload} disabled={!file || uploading || replacing}>
                    {uploading ? 'Processing...' : 'Upload & Explore'}
                </button>
                <button onClick={() => handleLoadLocal(false)} disabled={uploading || replacing} style={{ marginLeft: '5px' }}>
                    Load Original
                </button>
                {editedFileExists && (
                    <button
                        onClick={() => handleLoadLocal(true)}
                        disabled={uploading || replacing}
                        style={{ marginLeft: '5px', backgroundColor: viewingEdited ? '#4CAF50' : '#FFA500', color: 'white' }}
                    >
                        Load Edited
                    </button>
                )}

                {/* Download buttons */}
                {logos.length > 0 && (
                    <span style={{ marginLeft: '15px', borderLeft: '1px solid #ccc', paddingLeft: '15px' }}>
                        <button
                            onClick={handleDownloadOriginal}
                            disabled={uploading || replacing}
                            style={{ padding: '5px 10px', fontSize: '12px' }}
                            title="Download original .dat file"
                        >
                            Download Original
                        </button>
                        {editedFileExists && (
                            <button
                                onClick={handleDownloadEdited}
                                disabled={uploading || replacing}
                                style={{
                                    marginLeft: '5px',
                                    padding: '5px 10px',
                                    fontSize: '12px',
                                    backgroundColor: '#2196F3',
                                    color: 'white',
                                    border: 'none',
                                    borderRadius: '3px',
                                    cursor: 'pointer'
                                }}
                                title="Download modified .dat file"
                            >
                                Download Edited
                            </button>
                        )}
                    </span>
                )}

                {error && <span style={{ color: 'red', marginLeft: '10px' }}>{error}</span>}
                {logos.length > 0 && <span style={{ marginLeft: '20px' }}>Found {logos.length} entries</span>}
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
                                <div><strong>Size:</strong> {formatFileSize(logos[selectedIndex].size)}</div>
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

                            {/* Replace Image Section */}
                            <div style={{ background: '#fff3e0', padding: '15px', borderRadius: '5px', marginBottom: '20px', border: '1px solid #ffcc80' }}>
                                <h4 style={{ marginTop: 0 }}>Replace Image</h4>
                                <p style={{ fontSize: '12px', color: '#666', margin: '5px 0 10px 0' }}>
                                    Upload a PNG to replace this image. Changes will be saved to a copy of the .dat file.
                                </p>

                                {/* Resize Mode Selector */}
                                <div style={{ marginBottom: '10px' }}>
                                    <label style={{ fontWeight: 'bold', marginRight: '10px' }}>Resize Mode:</label>
                                    <select
                                        value={resizeMode}
                                        onChange={(e) => setResizeMode(e.target.value)}
                                        style={{ padding: '5px', marginRight: '15px' }}
                                        disabled={replacing}
                                    >
                                        <option value="fit">Fit (stretch/shrink to match original)</option>
                                        <option value="crop">Crop (select region to extract)</option>
                                        <option value="none">None (use as-is)</option>
                                    </select>
                                    <span style={{ fontSize: '11px', color: '#666' }}>
                                        Target: {logos[selectedIndex].width} x {logos[selectedIndex].height}
                                    </span>
                                </div>

                                <div style={{ display: 'flex', alignItems: 'center', gap: '10px', flexWrap: 'wrap' }}>
                                    <input
                                        type="file"
                                        accept=".png,.PNG"
                                        onChange={handleReplacementFileChange}
                                        ref={replaceFileInputRef}
                                        disabled={replacing}
                                    />
                                    <button
                                        onClick={handleReplaceImage}
                                        disabled={!replacementFile || replacing}
                                        style={{
                                            padding: '8px 16px',
                                            backgroundColor: replacementFile ? '#4CAF50' : '#ccc',
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: replacementFile && !replacing ? 'pointer' : 'not-allowed'
                                        }}
                                    >
                                        {replacing ? 'Replacing...' : 'Replace Image'}
                                    </button>
                                </div>
                                {replacementFile && (
                                    <div style={{ fontSize: '12px', color: '#666', marginTop: '5px' }}>
                                        Selected: {replacementFile.name} ({formatFileSize(replacementFile.size)})
                                        {replacementDimensions.width > 0 && (
                                            <span> - {replacementDimensions.width} x {replacementDimensions.height}</span>
                                        )}
                                    </div>
                                )}

                                {/* Crop Preview with Draggable Selection */}
                                {replacementPreview && resizeMode === 'crop' && (
                                    <div style={{ marginTop: '15px' }}>
                                        <div style={{ fontSize: '12px', color: '#666', marginBottom: '5px' }}>
                                            Drag the highlighted area to select the region to extract.
                                            Position: ({cropX}, {cropY})
                                        </div>
                                        <div
                                            ref={cropContainerRef}
                                            style={{
                                                position: 'relative',
                                                display: 'inline-block',
                                                border: '2px solid #333',
                                                cursor: 'crosshair',
                                                userSelect: 'none'
                                            }}
                                            onMouseDown={handleMouseDown}
                                        >
                                            <img
                                                src={replacementPreview}
                                                alt="Replacement preview"
                                                style={{
                                                    display: 'block',
                                                    maxWidth: '400px',
                                                    height: 'auto'
                                                }}
                                                draggable={false}
                                            />
                                            {/* Dark overlay outside crop area */}
                                            <div
                                                style={{
                                                    position: 'absolute',
                                                    top: 0,
                                                    left: 0,
                                                    right: 0,
                                                    bottom: 0,
                                                    backgroundColor: 'rgba(0, 0, 0, 0.5)',
                                                    pointerEvents: 'none',
                                                    clipPath: `polygon(
                                                        0% 0%, 0% 100%, 100% 100%, 100% 0%, 0% 0%,
                                                        ${(cropX / replacementDimensions.width) * 100}% ${(cropY / replacementDimensions.height) * 100}%,
                                                        ${(cropX / replacementDimensions.width) * 100}% ${((cropY + logos[selectedIndex].height) / replacementDimensions.height) * 100}%,
                                                        ${((cropX + logos[selectedIndex].width) / replacementDimensions.width) * 100}% ${((cropY + logos[selectedIndex].height) / replacementDimensions.height) * 100}%,
                                                        ${((cropX + logos[selectedIndex].width) / replacementDimensions.width) * 100}% ${(cropY / replacementDimensions.height) * 100}%,
                                                        ${(cropX / replacementDimensions.width) * 100}% ${(cropY / replacementDimensions.height) * 100}%
                                                    )`
                                                }}
                                            />
                                            {/* Crop area border */}
                                            <div
                                                style={{
                                                    position: 'absolute',
                                                    left: `${(cropX / replacementDimensions.width) * 100}%`,
                                                    top: `${(cropY / replacementDimensions.height) * 100}%`,
                                                    width: `${(logos[selectedIndex].width / replacementDimensions.width) * 100}%`,
                                                    height: `${(logos[selectedIndex].height / replacementDimensions.height) * 100}%`,
                                                    border: '2px dashed #fff',
                                                    boxSizing: 'border-box',
                                                    pointerEvents: 'none'
                                                }}
                                            />
                                        </div>
                                    </div>
                                )}

                                {/* Fit Preview */}
                                {replacementPreview && resizeMode === 'fit' && (
                                    <div style={{ marginTop: '15px' }}>
                                        <div style={{ fontSize: '12px', color: '#666', marginBottom: '5px' }}>
                                            Image will be stretched/shrunk to {logos[selectedIndex].width} x {logos[selectedIndex].height}
                                        </div>
                                        <img
                                            src={replacementPreview}
                                            alt="Replacement preview"
                                            style={{
                                                width: `${logos[selectedIndex].width}px`,
                                                height: `${logos[selectedIndex].height}px`,
                                                border: '2px solid #4CAF50',
                                                objectFit: 'fill'
                                            }}
                                        />
                                    </div>
                                )}

                                {/* None mode preview */}
                                {replacementPreview && resizeMode === 'none' && (
                                    <div style={{ marginTop: '15px' }}>
                                        <div style={{ fontSize: '12px', color: '#666', marginBottom: '5px' }}>
                                            Image will be used at its original size ({replacementDimensions.width} x {replacementDimensions.height})
                                        </div>
                                        <img
                                            src={replacementPreview}
                                            alt="Replacement preview"
                                            style={{
                                                maxWidth: '200px',
                                                height: 'auto',
                                                border: '2px solid #2196F3'
                                            }}
                                        />
                                    </div>
                                )}

                                {replaceSuccess && (
                                    <div style={{ marginTop: '10px', padding: '10px', backgroundColor: '#e8f5e9', borderRadius: '4px', color: '#2e7d32' }}>
                                        <strong>Success!</strong> {replaceSuccess.message}
                                        <div style={{ fontSize: '12px', marginTop: '5px' }}>
                                            <div>Edited file: {replaceSuccess.editedFile}</div>
                                            <div>Original size: {formatFileSize(replaceSuccess.originalSize)} → New size: {formatFileSize(replaceSuccess.newSize)}</div>
                                            {replaceSuccess.originalDimensions && replaceSuccess.newDimensions && (
                                                <div>
                                                    Dimensions: {replaceSuccess.originalDimensions.width}x{replaceSuccess.originalDimensions.height} →{' '}
                                                    {replaceSuccess.newDimensions.width}x{replaceSuccess.newDimensions.height}
                                                    {replaceSuccess.resizeMode && <span> (mode: {replaceSuccess.resizeMode})</span>}
                                                </div>
                                            )}
                                        </div>
                                        <div style={{ marginTop: '10px', display: 'flex', gap: '10px' }}>
                                            <button
                                                onClick={() => handleLoadLocal(true)}
                                                style={{ padding: '5px 10px' }}
                                            >
                                                View Edited File
                                            </button>
                                            <button
                                                onClick={handleDownloadEdited}
                                                style={{
                                                    padding: '5px 10px',
                                                    backgroundColor: '#2196F3',
                                                    color: 'white',
                                                    border: 'none',
                                                    borderRadius: '3px',
                                                    cursor: 'pointer'
                                                }}
                                            >
                                                Download Edited File
                                            </button>
                                        </div>
                                    </div>
                                )}
                            </div>

                            {logos[selectedIndex].pngBase64 ? (
                                <div style={{ border: '1px solid #ccc', padding: '10px', backgroundColor: 'white' }}>
                                    <h3>Logo Preview</h3>
                                    <img
                                        src={`data:image/png;base64,${logos[selectedIndex].pngBase64}`}
                                        alt={`Logo #${logos[selectedIndex].index}`}
                                        style={{ maxWidth: '100%', height: 'auto', imageRendering: 'pixelated' }}
                                    />
                                </div>
                            ) : logos[selectedIndex].rawBase64 ? (
                                <div style={{ border: '1px solid #ccc', padding: '10px' }}>
                                    <h3>Raw Bitmap Viewer</h3>
                                    <p>Could not convert to PNG. Use the controls below to inspect the raw pixel data.</p>
                                    <RawBitmapViewer base64Data={logos[selectedIndex].rawBase64} />
                                </div>
                            ) : (
                                <div style={{ border: '1px solid #ccc', padding: '10px' }}>
                                    <h3>No Data Available</h3>
                                    <p>No raw or PNG data available for this entry.</p>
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
