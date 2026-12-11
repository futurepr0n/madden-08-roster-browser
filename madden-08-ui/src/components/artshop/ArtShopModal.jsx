import React, { useEffect, useCallback, useState } from 'react';
import { ArtShopProvider, useArtShop } from './ArtShopContext';
import ArtShopCanvas from './ArtShopCanvas';
import ArtShopToolbar from './ArtShopToolbar';
import ArtShopPalette from './ArtShopPalette';
import ArtShopHistory from './ArtShopHistory';

// Extract palette from PNG by collecting unique colors
async function extractPaletteFromPng(pngBase64, width, height) {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => {
      const canvas = document.createElement('canvas');
      canvas.width = width;
      canvas.height = height;
      const ctx = canvas.getContext('2d');
      ctx.drawImage(img, 0, 0);

      const imageData = ctx.getImageData(0, 0, width, height);
      const colorMap = new Map();
      const palette = [];

      // Collect unique colors (up to 256)
      for (let i = 0; i < width * height; i++) {
        const r = imageData.data[i * 4];
        const g = imageData.data[i * 4 + 1];
        const b = imageData.data[i * 4 + 2];
        const a = imageData.data[i * 4 + 3];
        const key = `${r},${g},${b},${a}`;

        if (!colorMap.has(key) && palette.length < 256) {
          colorMap.set(key, palette.length);
          palette.push({ r, g, b, a });
        }
      }

      // Pad palette to 256 colors if needed
      while (palette.length < 256) {
        palette.push({ r: 0, g: 0, b: 0, a: 255 });
      }

      resolve(palette);
    };
    img.onerror = () => reject(new Error('Failed to load image for palette extraction'));
    img.src = `data:image/png;base64,${pngBase64}`;
  });
}

// Modal wrapper that provides context
export default function ArtShopModal({ isOpen, onClose, imageData }) {
  if (!isOpen) return null;

  return (
    <ArtShopProvider>
      <ArtShopModalInner onClose={onClose} imageData={imageData} />
    </ArtShopProvider>
  );
}

// Inner component that uses the context
function ArtShopModalInner({ onClose, imageData }) {
  const { state, actions } = useArtShop();
  const [saveStatus, setSaveStatus] = useState(null);
  const [loadStarted, setLoadStarted] = useState(false);
  const [playgroundInfo, setPlaygroundInfo] = useState(null);
  const [hasSaved, setHasSaved] = useState(false);

  // Load image data when modal opens (only once)
  useEffect(() => {
    if (!imageData || loadStarted) return;
    setLoadStarted(true);

    const load = async () => {
      actions.setLoading(true);

      try {
        // Step 1: Prepare playground copy
        let workingFileName = imageData.datFileName;
        try {
          const prepareRes = await fetch('/api/imageedit/prepare-for-edit', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ datFileName: imageData.datFileName }),
          });

          if (prepareRes.ok) {
            const prepareData = await prepareRes.json();
            workingFileName = prepareData.playgroundFileName;
            setPlaygroundInfo(prepareData);
            console.log('Working with playground copy:', prepareData.playgroundFileName);
          }
        } catch (prepareError) {
          console.warn('Could not prepare playground copy, using original:', prepareError);
        }

        // Step 2: Fetch palette from the working file
        let palette = null;
        try {
          const paletteRes = await fetch(
            `/api/imageedit/palette/${encodeURIComponent(workingFileName)}/${imageData.entryIndex}`
          );

          if (paletteRes.ok) {
            const paletteData = await paletteRes.json();
            palette = [];
            const paletteBytes = Uint8Array.from(atob(paletteData.paletteBase64), c => c.charCodeAt(0));
            for (let i = 0; i < 256; i++) {
              palette.push({
                r: paletteBytes[i * 4],
                g: paletteBytes[i * 4 + 1],
                b: paletteBytes[i * 4 + 2],
                a: paletteBytes[i * 4 + 3],
              });
            }
          }
        } catch (fetchError) {
          console.warn('Could not fetch palette from server, extracting from PNG:', fetchError);
        }

        // If no palette from server, extract colors from the PNG
        if (!palette) {
          palette = await extractPaletteFromPng(imageData.pngBase64, imageData.width, imageData.height);
        }

        // Convert PNG to indexed pixels using the palette
        const pixels = await actions.loadFromPng(
          imageData.pngBase64,
          palette,
          imageData.width,
          imageData.height
        );

        actions.setImage({
          pixels,
          palette,
          width: imageData.width,
          height: imageData.height,
          datFileName: workingFileName, // Use the playground filename
          entryIndex: imageData.entryIndex,
          originalPngBase64: imageData.pngBase64,
        });
      } catch (error) {
        console.error('Error loading image:', error);
        actions.setError(error.message);
      }
    };

    load();
  }, [imageData, loadStarted, actions]);

  const handleClose = useCallback(() => {
    if (state.isDirty) {
      if (!window.confirm('You have unsaved changes. Are you sure you want to close?')) {
        return;
      }
    }
    actions.reset();
    // Pass back info about what happened so LogoExplorer can update its view
    onClose({
      saved: hasSaved,
      playgroundFileName: playgroundInfo?.playgroundFileName || null,
      originalFileName: playgroundInfo?.originalFileName || null,
    });
  }, [state.isDirty, actions, onClose, hasSaved, playgroundInfo]);

  // Handle keyboard shortcuts
  useEffect(() => {
    const handleKeyDown = (e) => {
      // Check for modifier keys
      const isCtrl = e.ctrlKey || e.metaKey;

      if (isCtrl && e.key === 'z' && !e.shiftKey) {
        e.preventDefault();
        actions.undo();
      } else if (isCtrl && (e.key === 'y' || (e.key === 'z' && e.shiftKey))) {
        e.preventDefault();
        actions.redo();
      } else if (e.key === 'b' && !isCtrl) {
        actions.setTool('brush');
      } else if (e.key === 'e' && !isCtrl) {
        actions.setTool('eraser');
      } else if (e.key === 'i' && !isCtrl) {
        actions.setTool('eyedropper');
      } else if (e.key === 'g' && !isCtrl) {
        actions.setTool('fill');
      } else if (e.key === 'r' && !isCtrl) {
        actions.setTool('colorReplace');
      } else if (e.key === '[') {
        actions.setBrushSize(state.brushSize - 1);
      } else if (e.key === ']') {
        actions.setBrushSize(state.brushSize + 1);
      } else if (e.key === 'Escape') {
        handleClose();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [state.brushSize, actions, handleClose]);

  const handleSave = async () => {
    if (!state.pixels || !state.palette) return;

    actions.setSaving(true);
    setSaveStatus(null);

    try {
      // Convert palette to base64
      const paletteBytes = new Uint8Array(1024);
      for (let i = 0; i < 256; i++) {
        paletteBytes[i * 4] = state.palette[i].r;
        paletteBytes[i * 4 + 1] = state.palette[i].g;
        paletteBytes[i * 4 + 2] = state.palette[i].b;
        paletteBytes[i * 4 + 3] = state.palette[i].a;
      }
      const paletteBase64 = btoa(String.fromCharCode(...paletteBytes));

      // Convert pixels to base64
      const pixelsBase64 = btoa(String.fromCharCode(...state.pixels));

      const response = await fetch('/api/imageedit/save-indexed', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          datFileName: state.datFileName,
          entryIndex: state.entryIndex,
          width: state.width,
          height: state.height,
          paletteBase64,
          pixelsBase64,
        }),
      });

      if (!response.ok) {
        const text = await response.text();
        throw new Error(text || 'Save failed');
      }

      const result = await response.json();
      actions.markClean();
      setHasSaved(true);
      setSaveStatus({ success: true, message: result.message || 'Saved successfully!' });
    } catch (error) {
      console.error('Save error:', error);
      setSaveStatus({ success: false, message: error.message });
    } finally {
      actions.setSaving(false);
    }
  };

  return (
    <div style={styles.overlay}>
      <div style={styles.modal}>
        {/* Header */}
        <div style={styles.header}>
          <h2 style={styles.title}>
            Art Shop
            {state.isDirty && <span style={styles.dirtyIndicator}>*</span>}
          </h2>
          <div style={styles.headerInfo}>
            {state.width > 0 && (
              <span style={styles.dimensions}>
                {state.width} x {state.height}
              </span>
            )}
            {playgroundInfo && (
              <span style={styles.playgroundBadge}>
                Working Copy
              </span>
            )}
            <span style={styles.fileName}>
              {state.datFileName} #{state.entryIndex}
            </span>
          </div>
          <div style={styles.headerActions}>
            <button
              onClick={handleSave}
              disabled={state.isSaving || !state.isDirty}
              style={{
                ...styles.saveButton,
                opacity: state.isSaving || !state.isDirty ? 0.5 : 1,
              }}
            >
              {state.isSaving ? 'Saving...' : 'Save'}
            </button>
            <button onClick={handleClose} style={styles.closeButton}>
              Close
            </button>
          </div>
        </div>

        {/* Save status message */}
        {saveStatus && (
          <div
            style={{
              ...styles.statusBar,
              backgroundColor: saveStatus.success ? '#4caf50' : '#f44336',
            }}
          >
            {saveStatus.message}
          </div>
        )}

        {/* Loading state */}
        {state.isLoading && (
          <div style={styles.loadingOverlay}>
            <div style={styles.spinner} />
            <span>Loading image...</span>
          </div>
        )}

        {/* Error state */}
        {state.error && (
          <div style={styles.errorBanner}>
            Error: {state.error}
          </div>
        )}

        {/* Main content area */}
        <div style={styles.content}>
          {/* Left sidebar - Tools */}
          <div style={styles.leftSidebar}>
            <ArtShopToolbar />
            <ArtShopHistory />
          </div>

          {/* Center - Canvas */}
          <div style={styles.canvasContainer}>
            <ArtShopCanvas />
          </div>

          {/* Right sidebar - Palette */}
          <div style={styles.rightSidebar}>
            <ArtShopPalette />
          </div>
        </div>

        {/* Footer with keyboard shortcuts */}
        <div style={styles.footer}>
          <span style={styles.shortcut}>B: Brush</span>
          <span style={styles.shortcut}>E: Eraser</span>
          <span style={styles.shortcut}>I: Eyedropper</span>
          <span style={styles.shortcut}>G: Fill</span>
          <span style={styles.shortcut}>R: Replace</span>
          <span style={styles.shortcut}>[ / ]: Size</span>
          <span style={styles.shortcut}>Ctrl+Z: Undo</span>
          <span style={styles.shortcut}>Ctrl+Y: Redo</span>
        </div>
      </div>
    </div>
  );
}

const styles = {
  overlay: {
    position: 'fixed',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
    backgroundColor: 'rgba(0, 0, 0, 0.8)',
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    zIndex: 1000,
  },
  modal: {
    backgroundColor: '#1a1a2e',
    borderRadius: '8px',
    width: '95vw',
    height: '95vh',
    maxWidth: '1800px',
    maxHeight: '1000px',
    display: 'flex',
    flexDirection: 'column',
    boxShadow: '0 20px 60px rgba(0, 0, 0, 0.5)',
    overflow: 'hidden',
  },
  header: {
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'space-between',
    padding: '12px 20px',
    backgroundColor: '#16213e',
    borderBottom: '1px solid #0f3460',
  },
  title: {
    margin: 0,
    fontSize: '18px',
    fontWeight: 'bold',
    color: '#e94560',
  },
  dirtyIndicator: {
    color: '#ffd700',
    marginLeft: '4px',
  },
  headerInfo: {
    display: 'flex',
    gap: '20px',
    color: '#8892b0',
    fontSize: '13px',
  },
  dimensions: {
    fontFamily: 'monospace',
  },
  fileName: {
    fontFamily: 'monospace',
  },
  playgroundBadge: {
    backgroundColor: '#4caf50',
    color: 'white',
    padding: '2px 8px',
    borderRadius: '4px',
    fontSize: '11px',
    fontWeight: 'bold',
  },
  headerActions: {
    display: 'flex',
    gap: '10px',
  },
  saveButton: {
    padding: '8px 20px',
    backgroundColor: '#4caf50',
    color: 'white',
    border: 'none',
    borderRadius: '4px',
    cursor: 'pointer',
    fontWeight: 'bold',
  },
  closeButton: {
    padding: '8px 20px',
    backgroundColor: '#444',
    color: 'white',
    border: 'none',
    borderRadius: '4px',
    cursor: 'pointer',
  },
  statusBar: {
    padding: '8px 20px',
    color: 'white',
    fontSize: '13px',
    textAlign: 'center',
  },
  content: {
    display: 'flex',
    flex: 1,
    overflow: 'hidden',
  },
  leftSidebar: {
    width: '200px',
    backgroundColor: '#16213e',
    borderRight: '1px solid #0f3460',
    display: 'flex',
    flexDirection: 'column',
    overflow: 'hidden',
  },
  canvasContainer: {
    flex: 1,
    backgroundColor: '#0d1117',
    overflow: 'hidden',
    position: 'relative',
  },
  rightSidebar: {
    width: '280px',
    backgroundColor: '#16213e',
    borderLeft: '1px solid #0f3460',
    overflow: 'hidden',
  },
  footer: {
    padding: '8px 20px',
    backgroundColor: '#16213e',
    borderTop: '1px solid #0f3460',
    display: 'flex',
    gap: '15px',
    flexWrap: 'wrap',
    justifyContent: 'center',
  },
  shortcut: {
    fontSize: '11px',
    color: '#8892b0',
    fontFamily: 'monospace',
  },
  loadingOverlay: {
    position: 'absolute',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
    backgroundColor: 'rgba(0, 0, 0, 0.7)',
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    justifyContent: 'center',
    color: 'white',
    gap: '16px',
    zIndex: 10,
  },
  spinner: {
    width: '40px',
    height: '40px',
    border: '4px solid #333',
    borderTop: '4px solid #e94560',
    borderRadius: '50%',
    animation: 'spin 1s linear infinite',
  },
  errorBanner: {
    padding: '10px 20px',
    backgroundColor: '#f44336',
    color: 'white',
    fontSize: '13px',
  },
};

// Add spinner animation
const styleSheet = document.createElement('style');
styleSheet.textContent = `
  @keyframes spin {
    0% { transform: rotate(0deg); }
    100% { transform: rotate(360deg); }
  }
`;
document.head.appendChild(styleSheet);
