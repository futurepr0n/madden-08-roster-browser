import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { explorerApi } from '../api';
import { HostedFilesSelector } from './HostedFilesSelector';

export function FileLoader({ onFileOpened, onTerfLoaded, onPlaybookFileLoaded }) {
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState(null);
    const [activeTab, setActiveTab] = useState('hosted'); // 'hosted' or 'upload'
    const navigate = useNavigate();

    const handleFileUpload = async (e) => {
        const file = e.target.files[0];
        if (!file) return;

        // Reset input so same file can be selected again
        e.target.value = '';

        // Validation
        const MAX_SIZE = 50 * 1024 * 1024; // 50MB for .dat files
        const ALLOWED_EXTS = ['.ros', '.fra', '.db', '.net', '.dat'];
        const fileExt = file.name.substring(file.name.lastIndexOf('.')).toLowerCase();

        if (file.size > MAX_SIZE) {
            setError(`File is too large (${(file.size / 1024 / 1024).toFixed(2)}MB). Max size is 50MB.`);
            return;
        }

        if (!ALLOWED_EXTS.includes(fileExt)) {
            setError(`Invalid file type. Allowed: ${ALLOWED_EXTS.join(', ')}`);
            return;
        }

        setLoading(true);
        setError(null);
        try {
            // Use universal upload endpoint with format detection
            const formData = new FormData();
            formData.append('file', file);
            const response = await fetch('/api/files/upload', {
                method: 'POST',
                body: formData
            });

            if (!response.ok) {
                const err = await response.json();
                throw new Error(err.error || 'Failed to upload file');
            }

            const result = await response.json();
            const detection = result.detection;

            console.log('File format detection:', detection);

            // Route based on detected format
            switch (detection.recommendedExplorer) {
                case 'art':
                    // Navigate to Art Explorer
                    navigate('/logos', {
                        state: {
                            artFile: {
                                fileName: result.originalName,
                                path: result.path,
                                isPlayground: true,
                                format: detection.format,
                                imageCount: detection.imageCount || detection.terfEntryCount
                            }
                        }
                    });
                    break;

                case 'terf':
                    // Load in TERF explorer - need to reload via TERF API
                    const terfResponse = await fetch('/api/terf/load', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ path: result.path })
                    });
                    if (terfResponse.ok) {
                        const terfResult = await terfResponse.json();
                        if (onTerfLoaded) {
                            onTerfLoaded(terfResult);
                        }
                        navigate('/terf');
                    } else {
                        // Fallback to Table Explorer
                        navigate('/explorer');
                    }
                    break;

                case 'playbook':
                    // Playbook file
                    if (onPlaybookFileLoaded) {
                        onPlaybookFileLoaded({
                            path: result.path,
                            originalName: file.name
                        });
                    }
                    navigate('/playbook');
                    break;

                case 'table':
                    // TDB/Roster/Franchise file - navigate to appropriate view
                    if (detection.format === 'roster' || detection.format === 'franchise') {
                        onFileOpened({
                            path: result.path,
                            originalName: file.name
                        });
                        navigate('/');
                    } else {
                        // Generic TDB - use Table Explorer
                        onFileOpened({
                            path: result.path,
                            originalName: file.name
                        });
                        navigate('/explorer');
                    }
                    break;

                default:
                    // Unknown format - try Table Explorer as fallback
                    console.warn('Unknown format, trying Table Explorer:', detection);
                    if (detection.isTdb || detection.tables?.length > 0) {
                        onFileOpened({
                            path: result.path,
                            originalName: file.name
                        });
                        navigate('/explorer');
                    } else if (detection.isTerf) {
                        // Try TERF explorer
                        const fallbackTerfResponse = await fetch('/api/terf/load', {
                            method: 'POST',
                            headers: { 'Content-Type': 'application/json' },
                            body: JSON.stringify({ path: result.path })
                        });
                        if (fallbackTerfResponse.ok) {
                            const terfResult = await fallbackTerfResponse.json();
                            if (onTerfLoaded) {
                                onTerfLoaded(terfResult);
                            }
                            navigate('/terf');
                        }
                    } else {
                        setError(`Unsupported file format: ${detection.format || 'unknown'}. ${detection.error || ''}`);
                    }
                    break;
            }
        } catch (err) {
            setError(err.message);
        } finally {
            setLoading(false);
        }
    };

    const handleHostedFileSelected = async (fileInfo) => {
        // Check if it's a playbook file
        try {
            const fileTypeInfo = await explorerApi.getFileType();

            if (fileTypeInfo.fileType === 'playbook') {
                // It's a standalone playbook file
                if (onPlaybookFileLoaded) {
                    onPlaybookFileLoaded({
                        path: fileInfo.path,
                        originalName: fileInfo.originalName || fileInfo.name,
                        teamHint: fileTypeInfo.teamHint,
                        playbookTypeHint: fileTypeInfo.playbookTypeHint
                    });
                }
                navigate('/playbook');
            } else {
                // It's a roster/franchise file
                onFileOpened(fileInfo);
                navigate('/');
            }
        } catch {
            // If we can't determine file type, treat as roster file
            onFileOpened(fileInfo);
            navigate('/');
        }
    };

    const handleHostedTerfSelected = (terfData) => {
        if (onTerfLoaded) {
            onTerfLoaded(terfData);
        }
        navigate('/terf');
    };

    const handleArtFileSelected = (artFileInfo) => {
        // Navigate to Art Explorer with file info in state
        navigate('/logos', { state: { artFile: artFileInfo } });
    };

    return (
        <div style={{
            height: '100%',
            display: 'flex',
            flexDirection: 'column',
            overflow: 'hidden'
        }}>
            {/* Tab Header */}
            <div style={{
                display: 'flex',
                borderBottom: '1px solid var(--glass-border)',
                background: 'var(--surface-color)'
            }}>
                <button
                    onClick={() => setActiveTab('hosted')}
                    style={{
                        flex: 1,
                        padding: '1rem',
                        border: 'none',
                        background: activeTab === 'hosted' ? 'var(--accent-color-dim)' : 'transparent',
                        color: activeTab === 'hosted' ? 'var(--accent-color)' : 'var(--text-muted)',
                        borderBottom: activeTab === 'hosted' ? '2px solid var(--accent-color)' : '2px solid transparent',
                        cursor: 'pointer',
                        fontSize: '1rem',
                        fontWeight: activeTab === 'hosted' ? '600' : '400',
                        transition: 'all 0.15s ease'
                    }}
                >
                    Sample Files
                </button>
                <button
                    onClick={() => setActiveTab('upload')}
                    style={{
                        flex: 1,
                        padding: '1rem',
                        border: 'none',
                        background: activeTab === 'upload' ? 'var(--accent-color-dim)' : 'transparent',
                        color: activeTab === 'upload' ? 'var(--accent-color)' : 'var(--text-muted)',
                        borderBottom: activeTab === 'upload' ? '2px solid var(--accent-color)' : '2px solid transparent',
                        cursor: 'pointer',
                        fontSize: '1rem',
                        fontWeight: activeTab === 'upload' ? '600' : '400',
                        transition: 'all 0.15s ease'
                    }}
                >
                    Upload File
                </button>
            </div>

            {/* Tab Content */}
            <div style={{ flex: 1, overflow: 'auto' }}>
                {activeTab === 'hosted' ? (
                    <HostedFilesSelector
                        onFileSelected={handleHostedFileSelected}
                        onTerfSelected={handleHostedTerfSelected}
                        onArtFileSelected={handleArtFileSelected}
                    />
                ) : (
                    <div className="glass-panel" style={{
                        padding: '2rem',
                        maxWidth: '500px',
                        margin: '4rem auto',
                        textAlign: 'center'
                    }}>
                        <h2 style={{ fontSize: '1.5rem', fontWeight: 'bold', marginBottom: '1.5rem' }}>
                            Upload Your File
                        </h2>
                        <p style={{ color: 'var(--text-muted)', marginBottom: '1rem' }}>
                            Support for .ROS, .FRA, .DB, and .DAT files.
                        </p>
                        {error && (
                            <div style={{
                                color: 'var(--error-color)',
                                fontSize: '0.9rem',
                                marginBottom: '1rem',
                                padding: '0.5rem',
                                background: 'rgba(200, 50, 50, 0.1)',
                                borderRadius: '4px'
                            }}>
                                {error}
                            </div>
                        )}

                        <label className="btn btn-primary" style={{
                            padding: '1rem 2rem',
                            cursor: 'pointer',
                            display: 'inline-block'
                        }}>
                            {loading ? 'Uploading...' : 'Click to Upload File'}
                            <input
                                type="file"
                                onChange={handleFileUpload}
                                accept=".ros,.fra,.db,.net,.dat"
                                style={{ display: 'none' }}
                                disabled={loading}
                            />
                        </label>
                        <p style={{ marginTop: '1rem', fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                            Files are safe. The original is preserved, and edits are made on a session copy.
                        </p>

                        <div style={{
                            marginTop: '2rem',
                            padding: '1rem',
                            background: 'rgba(100, 150, 255, 0.1)',
                            borderRadius: '8px',
                            textAlign: 'left'
                        }}>
                            <h4 style={{ margin: '0 0 0.5rem 0', fontSize: '0.9rem' }}>Supported File Types:</h4>
                            <ul style={{
                                margin: 0,
                                paddingLeft: '1.25rem',
                                fontSize: '0.85rem',
                                color: 'var(--text-muted)'
                            }}>
                                <li><strong>.ros</strong> - Roster files</li>
                                <li><strong>.fra</strong> - Franchise files</li>
                                <li><strong>.db</strong> - Database files (playbooks, etc.)</li>
                                <li><strong>.dat</strong> - Game data (auto-detected: TERF, images, TDB)</li>
                            </ul>
                            <p style={{ margin: '0.75rem 0 0 0', fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                                Files are auto-detected and routed to the appropriate explorer.
                            </p>
                        </div>
                    </div>
                )}
            </div>
        </div>
    );
}
