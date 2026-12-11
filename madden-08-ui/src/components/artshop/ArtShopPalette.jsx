import React, { useState, useCallback } from 'react';
import { useArtShop } from './ArtShopContext';

export default function ArtShopPalette() {
  const { state, actions } = useArtShop();
  const [editingColor, setEditingColor] = useState(null);
  const [colorEditorValues, setColorEditorValues] = useState({ r: 0, g: 0, b: 0, a: 255 });

  const handleColorClick = useCallback((index) => {
    actions.setSelectedColor(index);
  }, [actions]);

  const handleColorDoubleClick = useCallback((index) => {
    if (!state.palette) return;
    const color = state.palette[index];
    setColorEditorValues({ ...color });
    setEditingColor(index);
  }, [state.palette]);

  const handleColorEditorChange = useCallback((channel, value) => {
    setColorEditorValues((prev) => ({
      ...prev,
      [channel]: Math.max(0, Math.min(255, parseInt(value) || 0)),
    }));
  }, []);

  const applyColorChange = useCallback(() => {
    if (editingColor === null || !state.palette) return;

    // Save to history
    const oldPalette = state.palette.map((c) => ({ ...c }));
    const newPalette = state.palette.map((c) => ({ ...c }));
    newPalette[editingColor] = { ...colorEditorValues };

    actions.pushHistory({
      type: 'palette',
      before: oldPalette,
      after: newPalette,
    });

    actions.setPaletteColor(editingColor, colorEditorValues);
    setEditingColor(null);
  }, [editingColor, colorEditorValues, state.palette, actions]);

  const cancelColorEdit = useCallback(() => {
    setEditingColor(null);
  }, []);

  // Find most used colors in the image
  const getColorUsage = useCallback(() => {
    if (!state.pixels) return new Map();
    const usage = new Map();
    for (const index of state.pixels) {
      usage.set(index, (usage.get(index) || 0) + 1);
    }
    return usage;
  }, [state.pixels]);

  const colorUsage = getColorUsage();

  // Get top 10 most used colors
  const topColors = [...colorUsage.entries()]
    .sort((a, b) => b[1] - a[1])
    .slice(0, 10)
    .map(([index]) => index);

  if (!state.palette) {
    return (
      <div style={styles.container}>
        <div style={styles.emptyState}>No palette loaded</div>
      </div>
    );
  }

  return (
    <div style={styles.container}>
      {/* Frequently used colors */}
      {topColors.length > 0 && (
        <div style={styles.section}>
          <div style={styles.sectionTitle}>Frequently Used</div>
          <div style={styles.frequentGrid}>
            {topColors.map((index) => {
              const color = state.palette[index];
              return (
                <div
                  key={index}
                  onClick={() => handleColorClick(index)}
                  style={{
                    ...styles.frequentSwatch,
                    backgroundColor: `rgba(${color.r}, ${color.g}, ${color.b}, ${color.a / 255})`,
                    border: state.selectedColorIndex === index
                      ? '2px solid #e94560'
                      : '1px solid #444',
                  }}
                  title={`Index ${index}: rgba(${color.r}, ${color.g}, ${color.b}, ${color.a})`}
                />
              );
            })}
          </div>
        </div>
      )}

      {/* Full 256-color palette */}
      <div style={styles.section}>
        <div style={styles.sectionTitle}>
          Full Palette ({state.palette.length} colors)
        </div>
        <div style={styles.paletteGrid}>
          {state.palette.map((color, index) => {
            const isUsed = colorUsage.has(index);
            const isSelected = state.selectedColorIndex === index;

            return (
              <div
                key={index}
                onClick={() => handleColorClick(index)}
                onDoubleClick={() => handleColorDoubleClick(index)}
                style={{
                  ...styles.paletteSwatch,
                  backgroundColor: `rgba(${color.r}, ${color.g}, ${color.b}, ${color.a / 255})`,
                  border: isSelected ? '2px solid #e94560' : '1px solid #222',
                  opacity: isUsed ? 1 : 0.5,
                }}
                title={`#${index}: rgba(${color.r}, ${color.g}, ${color.b}, ${color.a})${isUsed ? ` - ${colorUsage.get(index)} pixels` : ' (unused)'}`}
              />
            );
          })}
        </div>
        <div style={styles.paletteHint}>
          Double-click a color to edit it
        </div>
      </div>

      {/* Color Editor Modal */}
      {editingColor !== null && (
        <div style={styles.colorEditorOverlay}>
          <div style={styles.colorEditor}>
            <div style={styles.colorEditorTitle}>
              Edit Palette Color #{editingColor}
            </div>

            <div style={styles.colorEditorPreview}>
              <div style={styles.previewLabel}>Before</div>
              <div
                style={{
                  ...styles.previewSwatch,
                  backgroundColor: `rgba(${state.palette[editingColor].r}, ${state.palette[editingColor].g}, ${state.palette[editingColor].b}, ${state.palette[editingColor].a / 255})`,
                }}
              />
              <div style={styles.previewLabel}>After</div>
              <div
                style={{
                  ...styles.previewSwatch,
                  backgroundColor: `rgba(${colorEditorValues.r}, ${colorEditorValues.g}, ${colorEditorValues.b}, ${colorEditorValues.a / 255})`,
                }}
              />
            </div>

            <div style={styles.colorInputs}>
              {['r', 'g', 'b', 'a'].map((channel) => (
                <div key={channel} style={styles.colorInputRow}>
                  <label style={styles.colorInputLabel}>
                    {channel.toUpperCase()}
                  </label>
                  <input
                    type="range"
                    min="0"
                    max="255"
                    value={colorEditorValues[channel]}
                    onChange={(e) => handleColorEditorChange(channel, e.target.value)}
                    style={styles.colorSlider}
                  />
                  <input
                    type="number"
                    min="0"
                    max="255"
                    value={colorEditorValues[channel]}
                    onChange={(e) => handleColorEditorChange(channel, e.target.value)}
                    style={styles.colorNumberInput}
                  />
                </div>
              ))}
            </div>

            {/* Hex input */}
            <div style={styles.hexInput}>
              <label style={styles.colorInputLabel}>Hex</label>
              <input
                type="text"
                value={`#${colorEditorValues.r.toString(16).padStart(2, '0')}${colorEditorValues.g.toString(16).padStart(2, '0')}${colorEditorValues.b.toString(16).padStart(2, '0')}`}
                onChange={(e) => {
                  const hex = e.target.value.replace('#', '');
                  if (hex.length === 6) {
                    const r = parseInt(hex.substr(0, 2), 16);
                    const g = parseInt(hex.substr(2, 2), 16);
                    const b = parseInt(hex.substr(4, 2), 16);
                    if (!isNaN(r) && !isNaN(g) && !isNaN(b)) {
                      setColorEditorValues((prev) => ({ ...prev, r, g, b }));
                    }
                  }
                }}
                style={styles.hexInputField}
              />
            </div>

            <div style={styles.colorEditorNote}>
              Changing a palette color affects ALL pixels using this color instantly.
            </div>

            <div style={styles.colorEditorButtons}>
              <button onClick={cancelColorEdit} style={styles.cancelBtn}>
                Cancel
              </button>
              <button onClick={applyColorChange} style={styles.applyBtn}>
                Apply
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

const styles = {
  container: {
    height: '100%',
    display: 'flex',
    flexDirection: 'column',
    overflow: 'hidden',
  },
  emptyState: {
    padding: '20px',
    color: '#666',
    textAlign: 'center',
  },
  section: {
    padding: '12px',
    borderBottom: '1px solid #0f3460',
  },
  sectionTitle: {
    fontSize: '11px',
    fontWeight: 'bold',
    color: '#8892b0',
    textTransform: 'uppercase',
    marginBottom: '8px',
    letterSpacing: '0.5px',
  },
  frequentGrid: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: '4px',
  },
  frequentSwatch: {
    width: '24px',
    height: '24px',
    borderRadius: '3px',
    cursor: 'pointer',
    transition: 'transform 0.1s',
  },
  paletteGrid: {
    display: 'grid',
    gridTemplateColumns: 'repeat(16, 1fr)',
    gap: '1px',
    maxHeight: '400px',
    overflowY: 'auto',
    backgroundColor: '#111',
    padding: '2px',
    borderRadius: '4px',
  },
  paletteSwatch: {
    aspectRatio: '1',
    cursor: 'pointer',
    transition: 'transform 0.1s',
  },
  paletteHint: {
    fontSize: '10px',
    color: '#666',
    marginTop: '8px',
    textAlign: 'center',
  },
  colorEditorOverlay: {
    position: 'absolute',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
    backgroundColor: 'rgba(0, 0, 0, 0.8)',
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    zIndex: 100,
  },
  colorEditor: {
    backgroundColor: '#1a1a2e',
    borderRadius: '8px',
    padding: '20px',
    width: '300px',
    boxShadow: '0 10px 40px rgba(0, 0, 0, 0.5)',
  },
  colorEditorTitle: {
    fontSize: '14px',
    fontWeight: 'bold',
    color: '#e94560',
    marginBottom: '16px',
    textAlign: 'center',
  },
  colorEditorPreview: {
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    gap: '10px',
    marginBottom: '20px',
  },
  previewLabel: {
    fontSize: '11px',
    color: '#666',
  },
  previewSwatch: {
    width: '50px',
    height: '50px',
    borderRadius: '4px',
    border: '2px solid #444',
  },
  colorInputs: {
    display: 'flex',
    flexDirection: 'column',
    gap: '8px',
    marginBottom: '16px',
  },
  colorInputRow: {
    display: 'flex',
    alignItems: 'center',
    gap: '8px',
  },
  colorInputLabel: {
    width: '20px',
    fontSize: '12px',
    fontWeight: 'bold',
    color: '#888',
  },
  colorSlider: {
    flex: 1,
    accentColor: '#e94560',
  },
  colorNumberInput: {
    width: '50px',
    padding: '4px 6px',
    backgroundColor: '#2a2a4a',
    border: '1px solid #3a3a5a',
    borderRadius: '3px',
    color: 'white',
    fontSize: '12px',
    textAlign: 'center',
  },
  hexInput: {
    display: 'flex',
    alignItems: 'center',
    gap: '8px',
    marginBottom: '16px',
  },
  hexInputField: {
    flex: 1,
    padding: '6px 10px',
    backgroundColor: '#2a2a4a',
    border: '1px solid #3a3a5a',
    borderRadius: '3px',
    color: 'white',
    fontSize: '12px',
    fontFamily: 'monospace',
  },
  colorEditorNote: {
    fontSize: '10px',
    color: '#888',
    textAlign: 'center',
    marginBottom: '16px',
    fontStyle: 'italic',
  },
  colorEditorButtons: {
    display: 'flex',
    gap: '10px',
    justifyContent: 'flex-end',
  },
  cancelBtn: {
    padding: '8px 16px',
    backgroundColor: '#444',
    color: 'white',
    border: 'none',
    borderRadius: '4px',
    cursor: 'pointer',
    fontSize: '12px',
  },
  applyBtn: {
    padding: '8px 16px',
    backgroundColor: '#4caf50',
    color: 'white',
    border: 'none',
    borderRadius: '4px',
    cursor: 'pointer',
    fontSize: '12px',
    fontWeight: 'bold',
  },
};
