import React, { useState, useRef, useEffect, useCallback } from 'react';
import { useLocation } from 'react-router-dom';
import { workspaceApi } from '../api';
import RawBitmapViewer from './RawBitmapViewer';
import ArtShopModal from './artshop/ArtShopModal';

// Art file types - moved outside component for stability
const FILE_TYPES = [
    { value: 'logos', name: 'Team Logos', endpoint: '/api/files/explore/local', datFile: 'UIS_LIB_TEAM_LOGOS.dat' },
    { value: 'fieldart', name: 'Field Art', endpoint: '/api/files/explore/fieldart', datFile: 'FIELDART.dat' },
    { value: 'uniforms', name: 'Uniforms (2.1GB - Large)', endpoint: '/api/files/explore/uniforms', datFile: 'UNIFORMS.dat' },
    { value: 'logo-slivers', name: 'Logo Slivers', endpoint: '/api/files/explore/logo-slivers', datFile: 'UIS_LIB_LOGO_SLIVERS.dat' },
    { value: 'fe-backgrounds', name: 'FE Backgrounds', endpoint: '/api/files/explore/fe-backgrounds', datFile: 'UIS_LIB_FE_BACKGROUNDS.dat' },
    { value: 'team-fonts', name: 'Team Fonts', endpoint: '/api/files/explore/team-fonts', datFile: 'UIS_LIB_TEAM_FONTS.dat' }
];

const LAZY_THRESHOLD = 500; // Switch to lazy mode for files with this many+ entries
const ENTRIES_PER_PAGE = 50;

const LogoExplorer = ({ currentArtFile, onArtFileLoaded, currentWorkspace }) => {
    const location = useLocation();
    const [file, setFile] = useState(null);
    const [logos, setLogos] = useState([]);
    const [uploading, setUploading] = useState(false);
    const [error, setError] = useState('');
    const [fileTypeName, setFileTypeName] = useState('');
    const [currentDatFile, setCurrentDatFile] = useState('');
    const [selectedIndex, setSelectedIndex] = useState(null);

    // Lazy loading state
    const [lazyMode, setLazyMode] = useState(false);
    const [entryMetadata, setEntryMetadata] = useState([]); // Lightweight metadata for all entries
    const [currentPage, setCurrentPage] = useState(0);
    const [loadingEntries, setLoadingEntries] = useState(new Set()); // Indices currently being loaded
    const [pageLoading, setPageLoading] = useState(false); // Whether current page is auto-loading
    const entryCacheRef = useRef({}); // { [index]: { pngBase64, format, width, height, ... } }

    // Workspace file picker state
    const [workspaceFiles, setWorkspaceFiles] = useState([]);
    const [loadingWorkspaceFiles, setLoadingWorkspaceFiles] = useState(false);
    const [openingWorkspaceFile, setOpeningWorkspaceFile] = useState(false);

    // Ref to track if we've already processed the location state art file
    const hasProcessedLocationState = useRef(false);
    // Ref to access current selectedIndex without causing dependency updates
    const selectedIndexRef = useRef(selectedIndex);
    // Ref to track previous currentArtFile to detect when it transitions from set -> null
    const prevArtFileRef = useRef(currentArtFile);

    // Keep ref in sync with state
    useEffect(() => {
        selectedIndexRef.current = selectedIndex;
    }, [selectedIndex]);

    // Edit mode state
    const [replacementFile, setReplacementFile] = useState(null);
    const [replacementPreview, setReplacementPreview] = useState(null);
    const [replacementDimensions, setReplacementDimensions] = useState({ width: 0, height: 0 });
    const [replacing, setReplacing] = useState(false);
    const [replaceSuccess, setReplaceSuccess] = useState(null);
    const replaceFileInputRef = useRef(null);

    // Resize/crop options
    const [resizeMode, setResizeMode] = useState('fit'); // 'none', 'fit', 'crop'
    const [cropX, setCropX] = useState(0);
    const [cropY, setCropY] = useState(0);
    const [isDragging, setIsDragging] = useState(false);
    const [dragStart, setDragStart] = useState({ x: 0, y: 0 });
    const cropContainerRef = useRef(null);

    // Fetch workspace art files when workspace is active
    useEffect(() => {
        if (!currentWorkspace) {
            setWorkspaceFiles([]);
            return;
        }
        const fetchFiles = async () => {
            setLoadingWorkspaceFiles(true);
            try {
                const data = await workspaceApi.getFiles('art');
                setWorkspaceFiles(data);
            } catch {
                // Workspace files not available
                setWorkspaceFiles([]);
            } finally {
                setLoadingWorkspaceFiles(false);
            }
        };
        fetchFiles();
    }, [currentWorkspace?.id]);

    // Handle selecting a file from the workspace dropdown
    const handleWorkspaceFileSelect = async (fileName) => {
        if (!fileName) return;
        setOpeningWorkspaceFile(true);
        setError('');
        try {
            // Map filename to file type name
            const baseFileName = fileName.replace('_playground', '');
            const matchingType = FILE_TYPES.find(type =>
                type.datFile.toLowerCase() === baseFileName.toLowerCase()
            );
            if (matchingType) setFileTypeName(matchingType.name);

            await loadFromDatFile(fileName, false);
        } catch (err) {
            setError(err.message);
        } finally {
            setOpeningWorkspaceFile(false);
        }
    };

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

    // Load a single entry on-demand (for lazy mode)
    const loadSingleEntry = useCallback(async (datFileName, entryIndex) => {
        // Check cache first
        if (entryCacheRef.current[entryIndex]) {
            return entryCacheRef.current[entryIndex];
        }

        setLoadingEntries(prev => new Set([...prev, entryIndex]));
        try {
            const res = await fetch(`/api/files/explore/playground/${encodeURIComponent(datFileName)}/entry/${entryIndex}`);
            if (!res.ok) {
                const text = await res.text();
                throw new Error(`Failed to load entry ${entryIndex}: ${text}`);
            }
            const data = await res.json();
            // Cache the result
            entryCacheRef.current[entryIndex] = data;
            return data;
        } finally {
            setLoadingEntries(prev => {
                const next = new Set(prev);
                next.delete(entryIndex);
                return next;
            });
        }
    }, []);

    // Counter to force re-render when entry cache updates
    const [_cacheVersion, setCacheVersion] = useState(0);

    // Auto-load all entries for the current page when page changes or lazy mode activates
    useEffect(() => {
        if (!lazyMode || !currentDatFile || entryMetadata.length === 0) return;

        const pageStart = currentPage * ENTRIES_PER_PAGE;
        const pageEnd = Math.min(pageStart + ENTRIES_PER_PAGE, entryMetadata.length);
        const pageEntries = entryMetadata.slice(pageStart, pageEnd);

        // Find entries that need loading (not cached yet)
        const uncachedEntries = pageEntries.filter(meta => !entryCacheRef.current[meta.index]);
        if (uncachedEntries.length === 0) return;

        let cancelled = false;
        setPageLoading(true);

        const loadPage = async () => {
            // Load in batches of 5 to avoid overwhelming the server
            const BATCH_SIZE = 5;
            for (let i = 0; i < uncachedEntries.length; i += BATCH_SIZE) {
                if (cancelled) break;
                const batch = uncachedEntries.slice(i, i + BATCH_SIZE);
                await Promise.all(
                    batch.map(meta => loadSingleEntry(currentDatFile, meta.index).catch(err => {
                        console.warn(`Failed to load entry ${meta.index}:`, err.message);
                    }))
                );
                // Force re-render so thumbnails appear as they load
                if (!cancelled) setCacheVersion(v => v + 1);
            }
            if (!cancelled) setPageLoading(false);
        };

        loadPage();

        return () => {
            cancelled = true;
            setPageLoading(false);
        };
    }, [lazyMode, currentDatFile, currentPage, entryMetadata, loadSingleEntry]);

    const handleSelect = useCallback(async (index) => {
        setSelectedIndex(index);
        setReplacementFile(null);
        setReplaceSuccess(null);

        // In lazy mode, load the entry on-demand if not cached (fallback for edge cases)
        if (lazyMode && currentDatFile && !entryCacheRef.current[index]) {
            try {
                await loadSingleEntry(currentDatFile, index);
                setCacheVersion(v => v + 1);
            } catch (err) {
                setError(`Failed to load entry ${index}: ${err.message}`);
            }
        }
    }, [lazyMode, currentDatFile, loadSingleEntry]);

    const totalEntries = lazyMode ? entryMetadata.length : logos.length;

    const handleNext = () => {
        if (selectedIndex !== null && selectedIndex < totalEntries - 1) {
            handleSelect(selectedIndex + 1);
        }
    };

    const handlePrev = () => {
        if (selectedIndex !== null && selectedIndex > 0) {
            handleSelect(selectedIndex - 1);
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

    // Get the currently selected item data (works in both lazy and normal mode)
    const getSelectedItem = useCallback(() => {
        if (selectedIndex === null) return null;
        if (lazyMode) {
            return entryCacheRef.current[selectedIndex] || entryMetadata.find(m => m.index === selectedIndex) || null;
        }
        return logos[selectedIndex] || null;
    }, [selectedIndex, lazyMode, entryMetadata, logos]);

    // Get the target dimensions (from selected image)
    const getTargetDimensions = () => {
        const item = getSelectedItem();
        if (item && item.width && item.height) {
            return { width: item.width, height: item.height };
        }
        return { width: 64, height: 64 };
    };

    // Art Shop state
    const [artShopOpen, setArtShopOpen] = useState(false);
    const [artShopImageData, setArtShopImageData] = useState(null);
    const [isPlaygroundMode, setIsPlaygroundMode] = useState(false);

    // Load entries from a specific dat file (playground or original)
    const loadFromDatFile = useCallback(async (datFileName, preserveSelection = false) => {
        console.log(`Loading from dat file: ${datFileName}`);
        setUploading(true);
        setError('');

        try {
            // Step 1: Always fetch metadata first (instant, even for huge files)
            const metaRes = await fetch(`/api/files/explore/playground/${encodeURIComponent(datFileName)}/metadata`);

            if (!metaRes.ok) {
                const text = await metaRes.text();
                throw new Error(`Load failed: ${text}`);
            }

            const metaData = await metaRes.json();
            console.log(`Metadata loaded: ${metaData.entryCount} entries`);

            const prevSelectedIndex = preserveSelection ? selectedIndexRef.current : null;
            const isPlayground = datFileName.includes('_playground') || metaData.fileName?.includes('_playground');
            setIsPlaygroundMode(isPlayground);
            setCurrentDatFile(datFileName);

            // Step 2: Decide loading strategy based on entry count
            if (metaData.entryCount >= LAZY_THRESHOLD) {
                // Large file - use lazy/paginated mode
                console.log(`Large file (${metaData.entryCount} entries), using lazy mode`);
                setLazyMode(true);
                setEntryMetadata(metaData.entries || []);
                setLogos([]); // Clear full logos - we use entryMetadata in lazy mode
                entryCacheRef.current = {}; // Clear cache for new file
                setCurrentPage(0);

                // Notify parent
                if (onArtFileLoaded) {
                    const actualFileName = metaData.fileName || datFileName;
                    const originalFileName = actualFileName.replace('_playground', '');
                    onArtFileLoaded({
                        fileName: actualFileName,
                        originalFileName: originalFileName,
                        isPlayground: isPlayground,
                        entryCount: metaData.entryCount,
                        fileType: fileTypeName
                    });
                }

                if (preserveSelection && prevSelectedIndex !== null) {
                    setSelectedIndex(prevSelectedIndex);
                }
            } else {
                // Small file - load everything at once (existing behavior)
                console.log(`Small file (${metaData.entryCount} entries), loading all at once`);
                setLazyMode(false);
                setEntryMetadata([]);

                const res = await fetch(`/api/files/explore/playground/${encodeURIComponent(datFileName)}`);
                if (!res.ok) {
                    const text = await res.text();
                    throw new Error(`Load failed: ${text}`);
                }

                const data = await res.json();
                setLogos(data.entries || data.logos || []);

                if (onArtFileLoaded) {
                    const actualFileName = data.fileName || datFileName;
                    const originalFileName = actualFileName.replace('_playground', '');
                    onArtFileLoaded({
                        fileName: actualFileName,
                        originalFileName: originalFileName,
                        isPlayground: data.isPlayground || actualFileName.includes('_playground'),
                        entryCount: data.entries?.length || data.logos?.length || 0,
                        fileType: fileTypeName
                    });
                }

                if (preserveSelection && prevSelectedIndex !== null) {
                    setSelectedIndex(prevSelectedIndex);
                }
            }
        } catch (err) {
            console.error('Error loading from dat file:', err);
            setError(err.message);
        } finally {
            setUploading(false);
        }
    }, [onArtFileLoaded, fileTypeName]); // selectedIndex accessed via ref to prevent recreating function on selection change

    // Auto-load file if navigated from HostedFilesSelector with an art file
    useEffect(() => {
        // Only process once per navigation
        if (location.state?.artFile && !hasProcessedLocationState.current) {
            hasProcessedLocationState.current = true;
            const artFile = location.state.artFile;
            console.log('Auto-loading art file:', artFile);

            // Handle both regular and playground filenames
            // Support both 'fileName' (from FileLoader) and 'name' (from HostedFilesSelector)
            const fileName = artFile.fileName || artFile.name || '';
            const baseFileName = fileName.replace('_playground', '');

            // Map the filename to the correct file type (use base name for matching)
            const matchingType = FILE_TYPES.find(type =>
                type.datFile.toLowerCase() === baseFileName.toLowerCase()
            );

            if (matchingType) {
                setFileTypeName(matchingType.name);
            }

            // Load the actual file (could be playground or original)
            // Use loadFromDatFile which creates playground copy and notifies parent
            setTimeout(() => {
                loadFromDatFile(fileName, false);
            }, 100);

            // Clear the state to prevent re-loading on navigation
            window.history.replaceState({}, document.title);
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [location.state]); // Intentionally exclude loadFromDatFile to prevent infinite loop

    // Handle currentArtFile prop changes - load when set, clear state when closed
    useEffect(() => {
        const wasSet = prevArtFileRef.current !== null;
        const isNowNull = !currentArtFile;

        if (isNowNull && wasSet) {
            // File was explicitly closed from parent (transitioned from set -> null)
            console.log('Art file closed from parent, clearing state');
            setLogos([]);
            setSelectedIndex(null);
            setCurrentDatFile('');
            setFile(null);
            setError('');
            setReplaceSuccess(null);
            setIsPlaygroundMode(false);
            setReplacementFile(null);
            setReplacementPreview(null);
            setReplacementDimensions({ width: 0, height: 0 });
            setLazyMode(false);
            setEntryMetadata([]);
            setCurrentPage(0);
            entryCacheRef.current = {};
            hasProcessedLocationState.current = false;
        } else if (currentArtFile && currentArtFile.fileName && logos.length === 0 && entryMetadata.length === 0 && !uploading && !hasProcessedLocationState.current) {
            // File loaded - restore state
            console.log('Restoring art file from app state:', currentArtFile);
            loadFromDatFile(currentArtFile.fileName, false);
        }

        // Update ref to track previous value
        prevArtFileRef.current = currentArtFile;
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [currentArtFile]); // Intentionally exclude loadFromDatFile to prevent infinite loop

    // Open Art Shop for the selected image
    const handleOpenArtShop = useCallback(() => {
        const item = lazyMode
            ? entryCacheRef.current[selectedIndex]
            : logos[selectedIndex];
        if (selectedIndex === null || !item) return;

        if (!item.pngBase64) {
            setError('Cannot edit: No valid image data');
            return;
        }

        setArtShopImageData({
            pngBase64: item.pngBase64,
            width: item.width,
            height: item.height,
            datFileName: currentDatFile,
            entryIndex: item.index,
        });
        setArtShopOpen(true);
    }, [selectedIndex, logos, currentDatFile, lazyMode]);

    // Handle Art Shop close - switch to playground if edits were made
    const handleArtShopClose = useCallback((result) => {
        setArtShopOpen(false);
        setArtShopImageData(null);

        // If Art Shop saved to a playground file, switch to viewing that
        if (result?.playgroundFileName) {
            console.log('Art Shop saved to playground, switching to:', result.playgroundFileName);
            loadFromDatFile(result.playgroundFileName, true);
        } else if (result?.saved) {
            // If saved but no playground info, just reload current
            loadFromDatFile(currentDatFile, true);
        }
    }, [currentDatFile, loadFromDatFile]);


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

        const selectedLogo = lazyMode
            ? entryCacheRef.current[selectedIndex]
            : logos[selectedIndex];
        if (!selectedLogo) {
            setError('No image selected.');
            return;
        }

        setReplacing(true);
        setError('');
        setReplaceSuccess(null);

        try {
            // Ensure we're working with a playground copy
            let workingFileName = currentDatFile;
            if (!isPlaygroundMode) {
                const prepareRes = await fetch('/api/imageedit/prepare-for-edit', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ datFileName: currentDatFile }),
                });
                if (prepareRes.ok) {
                    const prepareData = await prepareRes.json();
                    workingFileName = prepareData.playgroundFileName;
                    console.log('Using playground copy for replacement:', workingFileName);
                }
            }

            const formData = new FormData();
            formData.append('datFileName', workingFileName);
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
                resizeMode: data.resizeMode,
                workingFileName: workingFileName
            });

            // Clear the file input and preview
            setReplacementFile(null);
            setReplacementPreview(null);
            setReplacementDimensions({ width: 0, height: 0 });
            if (replaceFileInputRef.current) {
                replaceFileInputRef.current.value = '';
            }

            // Switch to viewing the playground file
            if (!isPlaygroundMode && workingFileName !== currentDatFile) {
                loadFromDatFile(workingFileName, true);
            } else {
                // Reload current file to show updated image
                loadFromDatFile(currentDatFile, true);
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

    // Download the modified/playground file
    const handleDownloadModified = async () => {
        if (!currentDatFile) return;

        try {
            // Use the current dat file name (which could be a _playground version)
            const downloadFileName = isPlaygroundMode ? currentDatFile : currentDatFile.replace('.dat', '_playground.dat').replace('.DAT', '_playground.DAT');
            const response = await fetch(`/api/files/playground/download/${encodeURIComponent(downloadFileName)}`);

            if (!response.ok) {
                throw new Error('Download failed');
            }

            const blob = await response.blob();
            const url = window.URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = downloadFileName;
            document.body.appendChild(a);
            a.click();
            window.URL.revokeObjectURL(url);
            document.body.removeChild(a);
        } catch (err) {
            console.error('Download error:', err);
            setError('Failed to download modified file');
        }
    };

    return (
        <div style={{ padding: '20px', display: 'flex', flexDirection: 'column', height: '100vh' }}>
            <h1>Art Explorer{fileTypeName && logos.length > 0 ? ` - ${fileTypeName}` : ''}</h1>

            {/* Top Bar: Status and Upload */}
            <div style={{
                padding: '10px 15px',
                borderBottom: '1px solid var(--glass-border)',
                marginBottom: '10px',
                display: 'flex',
                alignItems: 'center',
                gap: '15px',
                flexWrap: 'wrap'
            }}>
                {/* Current file info */}
                {currentDatFile && (
                    <div style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: '8px',
                        padding: '6px 12px',
                        background: isPlaygroundMode ? 'rgba(34, 197, 94, 0.1)' : 'rgba(100, 150, 255, 0.1)',
                        borderRadius: '6px',
                        border: `1px solid ${isPlaygroundMode ? 'rgba(34, 197, 94, 0.3)' : 'rgba(100, 150, 255, 0.3)'}`
                    }}>
                        <span style={{ fontWeight: '500' }}>{currentDatFile}</span>
                        {isPlaygroundMode && (
                            <span style={{
                                fontSize: '0.7rem',
                                padding: '2px 6px',
                                background: 'rgba(34, 197, 94, 0.2)',
                                color: '#4ade80',
                                borderRadius: '3px'
                            }}>
                                Working Copy
                            </span>
                        )}
                        <span style={{ color: 'var(--text-muted)', fontSize: '0.85rem' }}>
                            {lazyMode ? entryMetadata.length : logos.length} entries
                            {lazyMode && <span style={{
                                fontSize: '0.65rem',
                                padding: '1px 5px',
                                background: 'rgba(255, 165, 0, 0.2)',
                                color: '#f59e0b',
                                borderRadius: '3px',
                                marginLeft: '6px'
                            }}>Lazy</span>}
                        </span>
                    </div>
                )}

                {/* Workspace file picker or no-file message */}
                {!currentDatFile && !uploading && (
                    currentWorkspace && workspaceFiles.length > 0 ? (
                        <div style={{ display: 'flex', alignItems: 'center', gap: '8px' }}>
                            <span style={{ color: 'var(--text-muted)', whiteSpace: 'nowrap' }}>Workspace:</span>
                            <select
                                onChange={(e) => handleWorkspaceFileSelect(e.target.value)}
                                disabled={openingWorkspaceFile}
                                style={{
                                    padding: '0.5rem 0.75rem',
                                    borderRadius: '6px',
                                    border: '1px solid var(--glass-border)',
                                    background: 'var(--surface-color)',
                                    color: 'var(--text-main)',
                                    fontSize: '0.85rem',
                                    minWidth: '250px',
                                    cursor: openingWorkspaceFile ? 'wait' : 'pointer'
                                }}
                                defaultValue=""
                            >
                                <option value="">-- Select art file --</option>
                                {workspaceFiles.map(f => (
                                    <option key={f.fileName} value={f.fileName}>
                                        {f.displayLabel} ({f.sizeFormatted})
                                    </option>
                                ))}
                            </select>
                            {openingWorkspaceFile && (
                                <span style={{ color: 'var(--accent-color)', fontSize: '0.85rem' }}>Loading...</span>
                            )}
                        </div>
                    ) : loadingWorkspaceFiles ? (
                        <div style={{ color: 'var(--text-muted)' }}>Loading workspace files...</div>
                    ) : (
                        <div style={{ color: 'var(--text-muted)' }}>
                            No file loaded. {currentWorkspace
                                ? 'No art files found in workspace. Upload directly below.'
                                : <>Select an art file from the <strong>Load Files</strong> page, or upload directly below.</>
                            }
                        </div>
                    )
                )}

                {/* Direct upload option */}
                <div style={{ display: 'flex', alignItems: 'center', gap: '8px', marginLeft: 'auto' }}>
                    <input
                        type="file"
                        onChange={handleFileChange}
                        accept=".dat,.DAT"
                        style={{ fontSize: '0.85rem' }}
                    />
                    <button
                        onClick={handleUpload}
                        disabled={!file || uploading || replacing}
                        className="btn btn-secondary"
                        style={{ fontSize: '0.85rem', padding: '6px 12px' }}
                    >
                        {uploading ? 'Processing...' : 'Upload & Explore'}
                    </button>
                </div>

                {error && <span style={{ color: 'var(--error-color)' }}>{error}</span>}
            </div>

            {/* Main Content Area */}
            <div style={{ display: 'flex', flex: 1, overflow: 'hidden' }}>

                {/* Left: Grid List */}
                {(lazyMode ? entryMetadata.length > 0 : logos.length > 0) && (
                    <div style={{ width: '350px', overflowY: 'auto', borderRight: '1px solid #ccc', paddingRight: '10px' }}>
                        {/* Pagination controls for lazy mode */}
                        {lazyMode && (
                            <div style={{
                                display: 'flex', alignItems: 'center', justifyContent: 'space-between',
                                padding: '8px 4px', borderBottom: '1px solid var(--glass-border)', marginBottom: '8px',
                                position: 'sticky', top: 0, background: 'var(--bg-color)', zIndex: 1
                            }}>
                                <button
                                    onClick={() => setCurrentPage(p => Math.max(0, p - 1))}
                                    disabled={currentPage === 0}
                                    style={{ padding: '4px 8px', fontSize: '12px' }}
                                >Prev</button>
                                <span style={{ fontSize: '12px', color: 'var(--text-muted)' }}>
                                    {currentPage * ENTRIES_PER_PAGE + 1}-{Math.min((currentPage + 1) * ENTRIES_PER_PAGE, entryMetadata.length)} of {entryMetadata.length}
                                    {pageLoading && <span style={{ color: '#3b82f6', marginLeft: '6px' }}>Loading...</span>}
                                </span>
                                <button
                                    onClick={() => setCurrentPage(p => Math.min(Math.ceil(entryMetadata.length / ENTRIES_PER_PAGE) - 1, p + 1))}
                                    disabled={(currentPage + 1) * ENTRIES_PER_PAGE >= entryMetadata.length}
                                    style={{ padding: '4px 8px', fontSize: '12px' }}
                                >Next</button>
                            </div>
                        )}

                        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(100px, 1fr))', gap: '10px' }}>
                            {lazyMode ? (
                                // Lazy mode: show current page of metadata entries with placeholder thumbnails
                                entryMetadata
                                    .slice(currentPage * ENTRIES_PER_PAGE, (currentPage + 1) * ENTRIES_PER_PAGE)
                                    .map((meta) => {
                                        const cached = entryCacheRef.current[meta.index];
                                        const isSelected = selectedIndex === meta.index;
                                        return (
                                            <div
                                                key={meta.index}
                                                onClick={() => handleSelect(meta.index)}
                                                style={{
                                                    border: isSelected ? '2px solid blue' : '1px solid #eee',
                                                    padding: '5px',
                                                    cursor: 'pointer',
                                                    backgroundColor: isSelected ? '#f0f8ff' : 'white'
                                                }}
                                            >
                                                <div style={{ fontSize: '10px', color: '#666' }}>
                                                    #{meta.index}
                                                    {(meta.width && meta.height) ? ` (${meta.width}x${meta.height})` : ''}
                                                </div>
                                                <div style={{ fontSize: '9px', fontFamily: 'monospace', overflow: 'hidden', whiteSpace: 'nowrap' }}>
                                                    {meta.format}{meta.isCompressed ? ' [C]' : ''}
                                                </div>
                                                {cached?.pngBase64 ? (
                                                    <img
                                                        src={`data:image/png;base64,${cached.pngBase64}`}
                                                        alt={`Entry #${meta.index}`}
                                                        style={{ width: '60px', height: '60px', objectFit: 'contain', marginTop: '5px' }}
                                                    />
                                                ) : (
                                                    <div style={{
                                                        height: '60px',
                                                        background: loadingEntries.has(meta.index) ? '#d4edfa' : '#f0f0f0',
                                                        display: 'flex', alignItems: 'center', justifyContent: 'center',
                                                        fontSize: '9px', color: '#999', marginTop: '5px',
                                                        flexDirection: 'column', gap: '2px'
                                                    }}>
                                                        {loadingEntries.has(meta.index) ? (
                                                            <span style={{ color: '#3b82f6' }}>Loading...</span>
                                                        ) : (
                                                            <span>{formatFileSize(meta.size)}</span>
                                                        )}
                                                    </div>
                                                )}
                                            </div>
                                        );
                                    })
                            ) : (
                                // Normal mode: show all entries with full PNG data
                                logos.map((logo, idx) => (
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
                                ))
                            )}
                        </div>

                        {/* Bottom pagination for lazy mode */}
                        {lazyMode && entryMetadata.length > ENTRIES_PER_PAGE && (
                            <div style={{
                                display: 'flex', alignItems: 'center', justifyContent: 'center',
                                padding: '8px 4px', marginTop: '8px', gap: '8px'
                            }}>
                                <button
                                    onClick={() => setCurrentPage(0)}
                                    disabled={currentPage === 0}
                                    style={{ padding: '4px 6px', fontSize: '11px' }}
                                >First</button>
                                <button
                                    onClick={() => setCurrentPage(p => Math.max(0, p - 1))}
                                    disabled={currentPage === 0}
                                    style={{ padding: '4px 8px', fontSize: '12px' }}
                                >Prev</button>
                                <input
                                    type="number"
                                    min={1}
                                    max={Math.ceil(entryMetadata.length / ENTRIES_PER_PAGE)}
                                    value={currentPage + 1}
                                    onChange={(e) => {
                                        const page = parseInt(e.target.value, 10) - 1;
                                        if (!isNaN(page) && page >= 0 && page < Math.ceil(entryMetadata.length / ENTRIES_PER_PAGE)) {
                                            setCurrentPage(page);
                                        }
                                    }}
                                    style={{ width: '50px', textAlign: 'center', padding: '3px', fontSize: '12px' }}
                                />
                                <span style={{ fontSize: '11px', color: '#999' }}>
                                    / {Math.ceil(entryMetadata.length / ENTRIES_PER_PAGE)}
                                </span>
                                <button
                                    onClick={() => setCurrentPage(p => Math.min(Math.ceil(entryMetadata.length / ENTRIES_PER_PAGE) - 1, p + 1))}
                                    disabled={(currentPage + 1) * ENTRIES_PER_PAGE >= entryMetadata.length}
                                    style={{ padding: '4px 8px', fontSize: '12px' }}
                                >Next</button>
                                <button
                                    onClick={() => setCurrentPage(Math.ceil(entryMetadata.length / ENTRIES_PER_PAGE) - 1)}
                                    disabled={(currentPage + 1) * ENTRIES_PER_PAGE >= entryMetadata.length}
                                    style={{ padding: '4px 6px', fontSize: '11px' }}
                                >Last</button>
                            </div>
                        )}
                    </div>
                )}

                {/* Right: Detail View */}
                <div style={{ flex: 1, padding: '20px', overflowY: 'auto' }}>
                    {selectedIndex !== null && (lazyMode ? (entryCacheRef.current[selectedIndex] || entryMetadata.find(m => m.index === selectedIndex)) : logos[selectedIndex]) ? (() => {
                        // Resolve the selected item data for both modes
                        const selectedItem = lazyMode
                            ? (entryCacheRef.current[selectedIndex] || entryMetadata.find(m => m.index === selectedIndex))
                            : logos[selectedIndex];
                        const isFullyLoaded = lazyMode ? !!entryCacheRef.current[selectedIndex] : true;

                        return (
                        <div>
                            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '20px' }}>
                                <button onClick={handlePrev} disabled={selectedIndex === 0}>&larr; Prev</button>
                                <h2>Item #{selectedItem.index}{loadingEntries.has(selectedIndex) ? ' (Loading...)' : ''}</h2>
                                <button onClick={handleNext} disabled={selectedIndex >= totalEntries - 1}>Next &rarr;</button>
                            </div>

                            <div style={{
                                background: 'var(--surface-color)',
                                padding: '15px',
                                borderRadius: '8px',
                                marginBottom: '20px',
                                border: '1px solid var(--glass-border)'
                            }}>
                                <h4 style={{ margin: '0 0 10px 0', color: 'var(--text-main)' }}>Image Info</h4>
                                <div style={{ color: 'var(--text-main)', marginBottom: '4px' }}><strong>Format:</strong> {selectedItem.format}</div>
                                {(selectedItem.width != null && selectedItem.height != null) && (
                                    <div style={{ color: 'var(--text-main)', marginBottom: '4px' }}><strong>Dimensions:</strong> {selectedItem.width} x {selectedItem.height}</div>
                                )}
                                <div style={{ color: 'var(--text-main)', marginBottom: '4px' }}><strong>Size:</strong> {formatFileSize(selectedItem.size)}</div>
                                {isFullyLoaded && (
                                    <div style={{ color: 'var(--text-main)' }}>
                                        <strong>Status:</strong>
                                        <span style={{ color: selectedItem.isValid ? 'var(--success-color)' : 'var(--error-color)' }}>
                                            {selectedItem.isValid ? ' Valid' : ' Invalid'}
                                        </span>
                                    </div>
                                )}
                                {!isFullyLoaded && (
                                    <div style={{ color: 'var(--text-muted)', fontSize: '12px', marginTop: '4px' }}>
                                        {selectedItem.isCompressed && <span>Compressed (algo {selectedItem.algo}) - </span>}
                                        Click to load full preview
                                    </div>
                                )}
                                {selectedItem.errorMessage && (
                                    <div style={{ color: 'var(--error-color)', fontSize: '12px', marginTop: '8px' }}>
                                        <strong>Error:</strong> {selectedItem.errorMessage}
                                    </div>
                                )}
                            </div>

                            {/* Edit in Art Shop Button */}
                            {selectedItem.pngBase64 && (
                                <div style={{ marginBottom: '20px' }}>
                                    <button
                                        onClick={handleOpenArtShop}
                                        style={{
                                            padding: '12px 24px',
                                            backgroundColor: '#e94560',
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '6px',
                                            cursor: 'pointer',
                                            fontSize: '14px',
                                            fontWeight: 'bold',
                                            width: '100%',
                                            display: 'flex',
                                            alignItems: 'center',
                                            justifyContent: 'center',
                                            gap: '8px'
                                        }}
                                    >
                                        <span style={{ fontSize: '18px' }}>🎨</span>
                                        Edit in Art Shop
                                    </button>
                                    <div style={{ fontSize: '11px', color: '#666', marginTop: '6px', textAlign: 'center' }}>
                                        Open the in-browser pixel editor with palette-aware tools
                                    </div>
                                </div>
                            )}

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
                                        Target: {selectedItem.width} x {selectedItem.height}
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
                                                        ${(cropX / replacementDimensions.width) * 100}% ${((cropY + selectedItem.height) / replacementDimensions.height) * 100}%,
                                                        ${((cropX + selectedItem.width) / replacementDimensions.width) * 100}% ${((cropY + selectedItem.height) / replacementDimensions.height) * 100}%,
                                                        ${((cropX + selectedItem.width) / replacementDimensions.width) * 100}% ${(cropY / replacementDimensions.height) * 100}%,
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
                                                    width: `${(selectedItem.width / replacementDimensions.width) * 100}%`,
                                                    height: `${(selectedItem.height / replacementDimensions.height) * 100}%`,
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
                                            Image will be stretched/shrunk to {selectedItem.width} x {selectedItem.height}
                                        </div>
                                        <img
                                            src={replacementPreview}
                                            alt="Replacement preview"
                                            style={{
                                                width: `${selectedItem.width}px`,
                                                height: `${selectedItem.height}px`,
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
                                                onClick={() => loadFromDatFile(replaceSuccess.editedFile?.replace('_edit', '_playground') || currentDatFile, true)}
                                                style={{ padding: '5px 10px' }}
                                            >
                                                View Modified File
                                            </button>
                                            <button
                                                onClick={handleDownloadModified}
                                                style={{
                                                    padding: '5px 10px',
                                                    backgroundColor: '#4caf50',
                                                    color: 'white',
                                                    border: 'none',
                                                    borderRadius: '3px',
                                                    cursor: 'pointer'
                                                }}
                                            >
                                                Download Modified File
                                            </button>
                                        </div>
                                    </div>
                                )}
                            </div>

                            {selectedItem.pngBase64 ? (
                                <div style={{ border: '1px solid #ccc', padding: '10px', backgroundColor: 'white' }}>
                                    <h3>Logo Preview</h3>
                                    <img
                                        src={`data:image/png;base64,${selectedItem.pngBase64}`}
                                        alt={`Logo #${selectedItem.index}`}
                                        style={{ maxWidth: '100%', height: 'auto', imageRendering: 'pixelated' }}
                                    />
                                </div>
                            ) : selectedItem.rawBase64 ? (
                                <div style={{ border: '1px solid #ccc', padding: '10px' }}>
                                    <h3>Raw Bitmap Viewer</h3>
                                    <p>Could not convert to PNG. Use the controls below to inspect the raw pixel data.</p>
                                    <RawBitmapViewer base64Data={selectedItem.rawBase64} />
                                </div>
                            ) : (
                                <div style={{ border: '1px solid #ccc', padding: '10px' }}>
                                    <h3>No Data Available</h3>
                                    <p>No raw or PNG data available for this entry.</p>
                                </div>
                            )}
                        </div>
                        );
                    })() : (
                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', height: '100%', color: '#999' }}>
                            Select an item from the list to view details
                        </div>
                    )}
                </div>
            </div>

            {/* Art Shop Modal */}
            <ArtShopModal
                isOpen={artShopOpen}
                onClose={handleArtShopClose}
                imageData={artShopImageData}
            />
        </div>
    );
};

export default LogoExplorer;
