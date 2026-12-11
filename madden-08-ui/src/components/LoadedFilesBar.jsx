import React from 'react';
import { useNavigate } from 'react-router-dom';

/**
 * LoadedFilesBar - Shows currently loaded files with actions
 *
 * Displays roster/franchise files and TERF archives with
 * clear, save, and download options available from any page.
 * Also shows GAMEDATA.dat source when viewing playbooks tab.
 */
export function LoadedFilesBar({
    currentFile,
    currentTerf,
    currentPlaybookFile,  // Standalone .db playbook file
    currentArtFile,       // Art file (logos, textures) { fileName, isPlayground, entryCount }
    editingTerfEntry,     // TERF entry being edited { index, contentCategory, openedIn, description, sourcePath }
    gameDataInfo,  // { fileName, directory, hasSessionCopy, path }
    currentWorkspace,     // { workspaceId, source, rosterPath, portraitsLoaded, portraitCount }
    activeTab,     // Current navigation tab
    onCloseFile,
    onSaveFile,
    onDownloadFile,
    onClearTerf,
    onClearPlaybookFile,
    onDownloadGameData,      // Download session copy or original
    onResetGameData,          // Discard session and reload original
    onDownloadArtFile,
    onCloseArtFile,
    onResetArtFile,
    onSaveTerfEntryBack,     // Save edited entry back to TERF archive
    onDiscardTerfEdit,        // Discard TERF entry edits
    onCloseWorkspace          // Close workspace and all files
}) {
    const navigate = useNavigate();

    // Determine which file the Table Explorer is actively reading from
    // ExplorerController prefers MaddenService (roster) over PlaybookFileService
    const isExplorerTab = activeTab === 'explorer';
    const rosterIsExplorerSource = isExplorerTab && !!currentFile;
    const playbookIsExplorerSource = isExplorerTab && !currentFile && !!currentPlaybookFile;

    // Don't render if nothing is loaded
    const hasGameDataToShow = activeTab === 'playbook' && gameDataInfo?.fileName;
    if (!currentFile && !currentTerf && !currentPlaybookFile && !currentArtFile && !editingTerfEntry && !hasGameDataToShow && !currentWorkspace) {
        return null;
    }

    return (
        <div style={{
            padding: '0.5rem 1rem',
            background: 'var(--surface-color)',
            borderBottom: '1px solid var(--glass-border)',
            display: 'flex',
            gap: '1rem',
            alignItems: 'center',
            flexWrap: 'wrap',
            fontSize: '0.85rem'
        }}>
            <span style={{
                color: 'var(--text-muted)',
                fontWeight: '500',
                fontSize: '0.75rem',
                textTransform: 'uppercase',
                letterSpacing: '0.05em'
            }}>
                {currentWorkspace ? 'Workspace:' : 'Loaded Files:'}
            </span>

            {/* Workspace Badge */}
            {currentWorkspace && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.375rem 0.75rem',
                    background: currentWorkspace.source === 'modded'
                        ? 'rgba(168, 85, 247, 0.1)' : 'rgba(59, 130, 246, 0.1)',
                    border: `1px solid ${currentWorkspace.source === 'modded'
                        ? 'rgba(168, 85, 247, 0.3)' : 'rgba(59, 130, 246, 0.3)'}`,
                    borderRadius: '6px'
                }}>
                    <span style={{
                        fontWeight: '500',
                        color: currentWorkspace.source === 'modded' ? '#c084fc' : '#60a5fa'
                    }}>
                        {currentWorkspace.source === 'modded' ? 'Modded' : 'Original'}
                    </span>
                    {currentWorkspace.portraitsLoaded && (
                        <span style={{
                            background: 'rgba(250, 204, 21, 0.2)',
                            color: '#facc15',
                            padding: '0.125rem 0.375rem',
                            borderRadius: '3px',
                            fontSize: '0.7rem',
                            fontWeight: '600',
                            border: '1px solid rgba(250, 204, 21, 0.4)'
                        }}>
                            Portraits
                        </span>
                    )}
                    {onCloseWorkspace && (
                        <button
                            onClick={onCloseWorkspace}
                            className="btn-icon"
                            title="Close workspace and all files"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid rgba(239, 68, 68, 0.3)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: '#ef4444',
                                marginLeft: '0.25rem'
                            }}
                        >
                            ✕
                        </button>
                    )}
                </div>
            )}

            {/* Roster/Franchise File */}
            {currentFile && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.375rem 0.75rem',
                    background: rosterIsExplorerSource
                        ? 'linear-gradient(135deg, rgba(34, 197, 94, 0.25), rgba(59, 130, 246, 0.2))'
                        : 'linear-gradient(135deg, rgba(34, 197, 94, 0.15), rgba(59, 130, 246, 0.1))',
                    border: rosterIsExplorerSource
                        ? '2px solid rgba(34, 197, 94, 0.7)'
                        : '1px solid rgba(34, 197, 94, 0.4)',
                    borderRadius: '6px'
                }}>
                    <span style={{ fontSize: '0.9rem' }}>📋</span>
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.125rem' }}>
                        <span style={{
                            maxWidth: '250px',
                            overflow: 'hidden',
                            textOverflow: 'ellipsis',
                            whiteSpace: 'nowrap',
                            fontWeight: '500'
                        }}>
                            {currentFile.originalName || 'Roster File'}
                        </span>
                        {currentFile.path && (
                            <span style={{
                                fontSize: '0.65rem',
                                color: 'var(--text-muted)',
                                maxWidth: '250px',
                                overflow: 'hidden',
                                textOverflow: 'ellipsis',
                                whiteSpace: 'nowrap'
                            }}>
                                Working: {currentFile.path.split(/[/\\]/).pop()}
                            </span>
                        )}
                    </div>
                    <span style={{
                        background: 'rgba(34, 197, 94, 0.2)',
                        color: '#4ade80',
                        padding: '0.125rem 0.375rem',
                        borderRadius: '3px',
                        fontSize: '0.7rem',
                        fontWeight: '600'
                    }}
                    title="Working on a session copy. Original file is never modified directly.">
                        Working Copy
                    </span>
                    {rosterIsExplorerSource && (
                        <span style={{
                            background: 'rgba(255, 255, 255, 0.15)',
                            color: '#e2e8f0',
                            padding: '0.125rem 0.375rem',
                            borderRadius: '3px',
                            fontSize: '0.7rem',
                            fontWeight: '600',
                            border: '1px solid rgba(255, 255, 255, 0.2)'
                        }}
                        title="Table Explorer is currently showing data from this file">
                            Explorer Active
                        </span>
                    )}

                    <div style={{ display: 'flex', gap: '0.25rem', marginLeft: '0.5rem' }}>
                        <button
                            onClick={onSaveFile}
                            className="btn-icon"
                            title="Save changes"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid var(--glass-border)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: 'var(--text-color)'
                            }}
                        >
                            💾
                        </button>
                        <button
                            onClick={onDownloadFile}
                            className="btn-icon"
                            title="Download & Close"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid var(--glass-border)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: 'var(--text-color)'
                            }}
                        >
                            ⬇️
                        </button>
                        <button
                            onClick={onCloseFile}
                            className="btn-icon"
                            title="Close file"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid rgba(239, 68, 68, 0.3)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: '#ef4444'
                            }}
                        >
                            ✕
                        </button>
                    </div>
                </div>
            )}

            {/* TERF Archive File */}
            {currentTerf && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.375rem 0.75rem',
                    background: 'rgba(168, 85, 247, 0.1)',
                    border: '1px solid rgba(168, 85, 247, 0.3)',
                    borderRadius: '6px'
                }}>
                    <span style={{ fontSize: '0.9rem' }}>📦</span>
                    <span style={{
                        maxWidth: '200px',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                        fontWeight: '500'
                    }}>
                        {currentTerf.originalName || currentTerf.path?.split(/[/\\]/).pop() || 'TERF Archive'}
                    </span>
                    <span style={{
                        color: 'var(--text-muted)',
                        fontSize: '0.75rem',
                        padding: '0.125rem 0.375rem',
                        background: 'rgba(255,255,255,0.1)',
                        borderRadius: '3px'
                    }}>
                        {currentTerf.entryCount} entries
                    </span>

                    <div style={{ display: 'flex', gap: '0.25rem', marginLeft: '0.5rem' }}>
                        <button
                            onClick={() => navigate('/terf')}
                            className="btn-icon"
                            title="View in TERF Explorer"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid var(--glass-border)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: 'var(--text-color)'
                            }}
                        >
                            👁️
                        </button>
                        <button
                            onClick={onClearTerf}
                            className="btn-icon"
                            title="Clear TERF archive"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid rgba(239, 68, 68, 0.3)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: '#ef4444'
                            }}
                        >
                            ✕
                        </button>
                    </div>
                </div>
            )}

            {/* TERF Entry Editing */}
            {editingTerfEntry && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.375rem 0.75rem',
                    background: 'linear-gradient(135deg, rgba(234, 179, 8, 0.15), rgba(249, 115, 22, 0.1))',
                    border: '2px solid rgba(234, 179, 8, 0.5)',
                    borderRadius: '6px'
                }}>
                    <span style={{ fontSize: '0.9rem' }}>TERF</span>
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.125rem' }}>
                        <span style={{
                            maxWidth: '300px',
                            overflow: 'hidden',
                            textOverflow: 'ellipsis',
                            whiteSpace: 'nowrap',
                            fontWeight: '500'
                        }}>
                            Editing Entry #{editingTerfEntry.index}
                            {editingTerfEntry.description && ` (${editingTerfEntry.description})`}
                        </span>
                        <span style={{
                            fontSize: '0.65rem',
                            color: 'var(--text-muted)',
                            maxWidth: '300px',
                            overflow: 'hidden',
                            textOverflow: 'ellipsis',
                            whiteSpace: 'nowrap'
                        }}>
                            {editingTerfEntry.contentCategory || 'Unknown'} | {editingTerfEntry.tableCount || '?'} tables
                            {editingTerfEntry.sourcePath && ` | ${editingTerfEntry.sourcePath.split(/[/\\]/).pop()}`}
                        </span>
                    </div>
                    <span style={{
                        background: 'rgba(234, 179, 8, 0.2)',
                        color: '#facc15',
                        padding: '0.125rem 0.375rem',
                        borderRadius: '3px',
                        fontSize: '0.7rem',
                        fontWeight: '600'
                    }}>
                        Editing
                    </span>

                    <div style={{ display: 'flex', gap: '0.375rem', marginLeft: '0.5rem' }}>
                        {onSaveTerfEntryBack && (
                            <button
                                onClick={onSaveTerfEntryBack}
                                title="Save changes back to TERF archive"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.7rem',
                                    background: 'rgba(34, 197, 94, 0.2)',
                                    border: '1px solid rgba(34, 197, 94, 0.4)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#4ade80',
                                    display: 'flex',
                                    alignItems: 'center',
                                    gap: '0.25rem'
                                }}
                            >
                                Save Back
                            </button>
                        )}
                        {onDiscardTerfEdit && (
                            <button
                                onClick={onDiscardTerfEdit}
                                title="Discard changes and return to TERF Explorer"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.7rem',
                                    background: 'rgba(239, 68, 68, 0.2)',
                                    border: '1px solid rgba(239, 68, 68, 0.4)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#f87171',
                                    display: 'flex',
                                    alignItems: 'center',
                                    gap: '0.25rem'
                                }}
                            >
                                Discard
                            </button>
                        )}
                    </div>
                </div>
            )}

            {/* Art File (logos, textures) */}
            {currentArtFile && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.375rem 0.75rem',
                    background: currentArtFile.isPlayground
                        ? 'linear-gradient(135deg, rgba(34, 197, 94, 0.15), rgba(59, 130, 246, 0.1))'
                        : 'rgba(249, 115, 22, 0.1)',
                    border: currentArtFile.isPlayground
                        ? '1px solid rgba(34, 197, 94, 0.4)'
                        : '1px solid rgba(249, 115, 22, 0.3)',
                    borderRadius: '6px'
                }}>
                    <span style={{ fontSize: '0.9rem' }}>🎨</span>
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.125rem' }}>
                        <span style={{
                            maxWidth: '250px',
                            overflow: 'hidden',
                            textOverflow: 'ellipsis',
                            whiteSpace: 'nowrap',
                            fontWeight: '500'
                        }}>
                            {currentArtFile.originalFileName || currentArtFile.fileName?.replace('_playground', '') || 'Art File'}
                        </span>
                        {currentArtFile.isPlayground && currentArtFile.fileName && (
                            <span style={{
                                fontSize: '0.65rem',
                                color: 'var(--text-muted)',
                                maxWidth: '250px',
                                overflow: 'hidden',
                                textOverflow: 'ellipsis',
                                whiteSpace: 'nowrap'
                            }}>
                                Working: {currentArtFile.fileName}
                            </span>
                        )}
                    </div>
                    {currentArtFile.entryCount > 0 && (
                        <span style={{
                            color: 'var(--text-muted)',
                            fontSize: '0.75rem',
                            padding: '0.125rem 0.375rem',
                            background: 'rgba(255,255,255,0.1)',
                            borderRadius: '3px'
                        }}>
                            {currentArtFile.entryCount} entries
                        </span>
                    )}
                    {currentArtFile.isPlayground && (
                        <span style={{
                            background: 'rgba(34, 197, 94, 0.2)',
                            color: '#4ade80',
                            padding: '0.125rem 0.375rem',
                            borderRadius: '3px',
                            fontSize: '0.7rem',
                            fontWeight: '600'
                        }}>
                            Working Copy
                        </span>
                    )}

                    <div style={{ display: 'flex', gap: '0.25rem', marginLeft: '0.5rem' }}>
                        <button
                            onClick={() => navigate('/logos')}
                            className="btn-icon"
                            title="View in Art Explorer"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid var(--glass-border)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: 'var(--text-color)'
                            }}
                        >
                            👁️
                        </button>
                        {currentArtFile.isPlayground && onDownloadArtFile && (
                            <button
                                onClick={onDownloadArtFile}
                                className="btn-icon"
                                title="Download modified file"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.75rem',
                                    background: 'transparent',
                                    border: '1px solid var(--glass-border)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: 'var(--text-color)'
                                }}
                            >
                                ⬇️
                            </button>
                        )}
                        {currentArtFile.isPlayground && onResetArtFile && (
                            <button
                                onClick={onResetArtFile}
                                className="btn-icon"
                                title="Discard changes"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.75rem',
                                    background: 'transparent',
                                    border: '1px solid rgba(239, 68, 68, 0.3)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#f87171'
                                }}
                            >
                                ↺
                            </button>
                        )}
                        {onCloseArtFile && (
                            <button
                                onClick={onCloseArtFile}
                                className="btn-icon"
                                title="Close art file"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.75rem',
                                    background: 'transparent',
                                    border: '1px solid rgba(239, 68, 68, 0.3)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#ef4444'
                                }}
                            >
                                ✕
                            </button>
                        )}
                    </div>
                </div>
            )}

            {/* Standalone Playbook File */}
            {currentPlaybookFile && (
                <div style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: '0.5rem',
                    padding: '0.375rem 0.75rem',
                    background: playbookIsExplorerSource
                        ? 'linear-gradient(135deg, rgba(34, 197, 94, 0.2), rgba(59, 130, 246, 0.2))'
                        : 'linear-gradient(135deg, rgba(34, 197, 94, 0.1), rgba(59, 130, 246, 0.1))',
                    border: playbookIsExplorerSource
                        ? '2px solid rgba(59, 130, 246, 0.7)'
                        : '1px solid rgba(34, 197, 94, 0.3)',
                    borderRadius: '6px'
                }}>
                    <span style={{ fontSize: '0.9rem' }}>📋</span>
                    <span style={{
                        maxWidth: '200px',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                        fontWeight: '500'
                    }}>
                        {currentPlaybookFile.originalName || 'Playbook File'}
                    </span>
                    {currentPlaybookFile.teamHint && (
                        <span style={{
                            color: 'var(--text-muted)',
                            fontSize: '0.75rem',
                            padding: '0.125rem 0.375rem',
                            background: 'rgba(255,255,255,0.1)',
                            borderRadius: '3px'
                        }}>
                            {currentPlaybookFile.teamHint}
                        </span>
                    )}
                    {playbookIsExplorerSource && (
                        <span style={{
                            background: 'rgba(255, 255, 255, 0.15)',
                            color: '#e2e8f0',
                            padding: '0.125rem 0.375rem',
                            borderRadius: '3px',
                            fontSize: '0.7rem',
                            fontWeight: '600',
                            border: '1px solid rgba(255, 255, 255, 0.2)'
                        }}
                        title="Table Explorer is currently showing data from this file">
                            Explorer Active
                        </span>
                    )}

                    <div style={{ display: 'flex', gap: '0.25rem', marginLeft: '0.5rem' }}>
                        <button
                            onClick={() => navigate('/playbook')}
                            className="btn-icon"
                            title="View in Playbook Editor"
                            style={{
                                padding: '0.25rem 0.5rem',
                                fontSize: '0.75rem',
                                background: 'transparent',
                                border: '1px solid var(--glass-border)',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                color: 'var(--text-color)'
                            }}
                        >
                            👁️
                        </button>
                        {onClearPlaybookFile && (
                            <button
                                onClick={onClearPlaybookFile}
                                className="btn-icon"
                                title="Close playbook file"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.75rem',
                                    background: 'transparent',
                                    border: '1px solid rgba(239, 68, 68, 0.3)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#ef4444'
                                }}
                            >
                                ✕
                            </button>
                        )}
                    </div>
                </div>
            )}

            {/* GAMEDATA.dat Source (when viewing playbooks) */}
            {activeTab === 'playbook' && gameDataInfo?.fileName && !currentPlaybookFile && (
                <div
                    style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: '0.5rem',
                        padding: '0.375rem 0.75rem',
                        background: 'linear-gradient(135deg, rgba(168, 85, 247, 0.1), rgba(59, 130, 246, 0.1))',
                        border: '1px solid rgba(168, 85, 247, 0.3)',
                        borderRadius: '6px'
                    }}
                    title={`Original: ${gameDataInfo.path}\nWorking copy: uploads/session copy\n\nYour original file is never modified directly. All edits are made to a cached session copy.`}
                >
                    <span style={{ fontSize: '0.9rem' }}>📦</span>
                    <span style={{
                        maxWidth: '200px',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                        fontWeight: '500'
                    }}>
                        {gameDataInfo.fileName}
                    </span>
                    {/* Show source directory if available */}
                    {gameDataInfo.sourceDirectory && (
                        <span style={{
                            color: 'var(--text-muted)',
                            fontSize: '0.75rem',
                            padding: '0.125rem 0.375rem',
                            background: 'rgba(255,255,255,0.1)',
                            borderRadius: '3px'
                        }}
                        title={`Original from: ${gameDataInfo.sourceDirectory}`}>
                            from {gameDataInfo.sourceDirectory}
                        </span>
                    )}
                    {/* Show Playground badge when working on a playground copy */}
                    {gameDataInfo.hasPlaygroundCopy && (
                        <span style={{
                            background: 'rgba(34, 197, 94, 0.2)',
                            color: '#4ade80',
                            padding: '0.125rem 0.375rem',
                            borderRadius: '3px',
                            fontSize: '0.7rem',
                            fontWeight: '600'
                        }}
                        title="Working on a playground copy. Original file is never modified.">
                            Playground
                        </span>
                    )}

                    {/* GAMEDATA action buttons - always visible */}
                    <div style={{ display: 'flex', gap: '0.375rem', marginLeft: '0.5rem' }}>
                        {/* Download button - always visible when handler exists */}
                        {onDownloadGameData && (
                            <button
                                onClick={onDownloadGameData}
                                title={gameDataInfo.hasSessionCopy ? "Download modified GAMEDATA.dat" : "Download original GAMEDATA.dat"}
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.7rem',
                                    background: 'rgba(59, 130, 246, 0.2)',
                                    border: '1px solid rgba(59, 130, 246, 0.4)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#60a5fa',
                                    display: 'flex',
                                    alignItems: 'center',
                                    gap: '0.25rem'
                                }}
                            >
                                <span>Download</span>
                            </button>
                        )}
                        {/* Reset - only when modified */}
                        {gameDataInfo.hasSessionCopy && onResetGameData && (
                            <button
                                onClick={onResetGameData}
                                title="Discard all changes and reset to original"
                                style={{
                                    padding: '0.25rem 0.5rem',
                                    fontSize: '0.7rem',
                                    background: 'rgba(239, 68, 68, 0.2)',
                                    border: '1px solid rgba(239, 68, 68, 0.4)',
                                    borderRadius: '4px',
                                    cursor: 'pointer',
                                    color: '#f87171',
                                    display: 'flex',
                                    alignItems: 'center',
                                    gap: '0.25rem'
                                }}
                            >
                                <span>Reset</span>
                            </button>
                        )}
                    </div>
                </div>
            )}
        </div>
    );
}

export default LoadedFilesBar;
