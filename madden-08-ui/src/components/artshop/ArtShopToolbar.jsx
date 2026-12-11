import React from 'react';
import { useArtShop } from './ArtShopContext';

const tools = [
  { id: 'brush', name: 'Brush', icon: '🖌️', shortcut: 'B', description: 'Draw with selected color' },
  { id: 'eraser', name: 'Eraser', icon: '🧽', shortcut: 'E', description: 'Erase to index 0' },
  { id: 'eyedropper', name: 'Eyedropper', icon: '💧', shortcut: 'I', description: 'Pick color from canvas' },
  { id: 'fill', name: 'Fill', icon: '🪣', shortcut: 'G', description: 'Flood fill area' },
  { id: 'colorReplace', name: 'Replace', icon: '🔄', shortcut: 'R', description: 'Replace color globally' },
];

export default function ArtShopToolbar() {
  const { state, actions } = useArtShop();

  return (
    <div style={styles.container}>
      <div style={styles.section}>
        <div style={styles.sectionTitle}>Tools</div>
        <div style={styles.toolGrid}>
          {tools.map((tool) => (
            <button
              key={tool.id}
              onClick={() => actions.setTool(tool.id)}
              style={{
                ...styles.toolButton,
                backgroundColor: state.currentTool === tool.id ? '#e94560' : '#2a2a4a',
                borderColor: state.currentTool === tool.id ? '#e94560' : '#3a3a5a',
              }}
              title={`${tool.name} (${tool.shortcut})\n${tool.description}`}
            >
              <span style={styles.toolIcon}>{tool.icon}</span>
              <span style={styles.toolName}>{tool.name}</span>
            </button>
          ))}
        </div>
      </div>

      <div style={styles.section}>
        <div style={styles.sectionTitle}>Brush Size</div>
        <div style={styles.brushSizeContainer}>
          <input
            type="range"
            min="1"
            max="32"
            value={state.brushSize}
            onChange={(e) => actions.setBrushSize(parseInt(e.target.value))}
            style={styles.slider}
          />
          <div style={styles.brushSizeValue}>{state.brushSize}px</div>
        </div>
        <div style={styles.brushPreview}>
          <div
            style={{
              width: `${Math.min(state.brushSize * 4, 64)}px`,
              height: `${Math.min(state.brushSize * 4, 64)}px`,
              backgroundColor: state.palette
                ? `rgba(${state.palette[state.selectedColorIndex]?.r || 0}, ${state.palette[state.selectedColorIndex]?.g || 0}, ${state.palette[state.selectedColorIndex]?.b || 0}, ${(state.palette[state.selectedColorIndex]?.a || 255) / 255})`
                : '#888',
              border: '1px solid #555',
            }}
          />
        </div>
      </div>

      <div style={styles.section}>
        <div style={styles.sectionTitle}>Selected Color</div>
        <div style={styles.colorInfo}>
          <div
            style={{
              ...styles.colorSwatch,
              backgroundColor: state.palette
                ? `rgba(${state.palette[state.selectedColorIndex]?.r || 0}, ${state.palette[state.selectedColorIndex]?.g || 0}, ${state.palette[state.selectedColorIndex]?.b || 0}, ${(state.palette[state.selectedColorIndex]?.a || 255) / 255})`
                : '#888',
            }}
          />
          <div style={styles.colorDetails}>
            <div style={styles.colorIndex}>Index: {state.selectedColorIndex}</div>
            {state.palette && state.palette[state.selectedColorIndex] && (
              <>
                <div style={styles.colorValue}>
                  R: {state.palette[state.selectedColorIndex].r}
                </div>
                <div style={styles.colorValue}>
                  G: {state.palette[state.selectedColorIndex].g}
                </div>
                <div style={styles.colorValue}>
                  B: {state.palette[state.selectedColorIndex].b}
                </div>
                <div style={styles.colorValue}>
                  A: {state.palette[state.selectedColorIndex].a}
                </div>
              </>
            )}
          </div>
        </div>
      </div>

      {/* Color replace status */}
      {state.currentTool === 'colorReplace' && (
        <div style={styles.section}>
          <div style={styles.sectionTitle}>Color Replace</div>
          <div style={styles.replaceInfo}>
            {state.replaceFromIndex !== null ? (
              <>
                <div style={styles.replaceStep}>
                  <span>From:</span>
                  <div
                    style={{
                      ...styles.miniSwatch,
                      backgroundColor: state.palette
                        ? `rgba(${state.palette[state.replaceFromIndex].r}, ${state.palette[state.replaceFromIndex].g}, ${state.palette[state.replaceFromIndex].b}, ${state.palette[state.replaceFromIndex].a / 255})`
                        : '#888',
                    }}
                  />
                  <span>#{state.replaceFromIndex}</span>
                </div>
                <div style={styles.replaceStep}>
                  <span>To:</span>
                  <div
                    style={{
                      ...styles.miniSwatch,
                      backgroundColor: state.palette
                        ? `rgba(${state.palette[state.selectedColorIndex].r}, ${state.palette[state.selectedColorIndex].g}, ${state.palette[state.selectedColorIndex].b}, ${state.palette[state.selectedColorIndex].a / 255})`
                        : '#888',
                    }}
                  />
                  <span>#{state.selectedColorIndex}</span>
                </div>
                <div style={styles.replaceHint}>Click canvas to replace</div>
                <button
                  onClick={() => actions.setReplaceFrom(null)}
                  style={styles.cancelButton}
                >
                  Cancel
                </button>
              </>
            ) : (
              <div style={styles.replaceHint}>
                Click on canvas to select color to replace
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

const styles = {
  container: {
    padding: '12px',
    display: 'flex',
    flexDirection: 'column',
    gap: '16px',
  },
  section: {
    backgroundColor: '#1a1a3a',
    borderRadius: '6px',
    padding: '10px',
  },
  sectionTitle: {
    fontSize: '11px',
    fontWeight: 'bold',
    color: '#8892b0',
    textTransform: 'uppercase',
    marginBottom: '8px',
    letterSpacing: '0.5px',
  },
  toolGrid: {
    display: 'flex',
    flexDirection: 'column',
    gap: '4px',
  },
  toolButton: {
    display: 'flex',
    alignItems: 'center',
    gap: '8px',
    padding: '8px 10px',
    border: '1px solid',
    borderRadius: '4px',
    cursor: 'pointer',
    transition: 'all 0.15s',
    textAlign: 'left',
  },
  toolIcon: {
    fontSize: '16px',
  },
  toolName: {
    fontSize: '12px',
    color: 'white',
    flex: 1,
  },
  brushSizeContainer: {
    display: 'flex',
    flexDirection: 'column',
    gap: '6px',
  },
  slider: {
    width: '100%',
    accentColor: '#e94560',
  },
  brushSizeValue: {
    fontSize: '12px',
    color: '#ccc',
    textAlign: 'center',
    fontFamily: 'monospace',
  },
  brushPreview: {
    display: 'flex',
    justifyContent: 'center',
    alignItems: 'center',
    marginTop: '8px',
    minHeight: '70px',
    backgroundColor: '#0d1117',
    borderRadius: '4px',
    padding: '8px',
  },
  colorInfo: {
    display: 'flex',
    gap: '10px',
    alignItems: 'flex-start',
  },
  colorSwatch: {
    width: '40px',
    height: '40px',
    borderRadius: '4px',
    border: '2px solid #555',
    flexShrink: 0,
  },
  colorDetails: {
    flex: 1,
    fontSize: '11px',
    color: '#ccc',
    fontFamily: 'monospace',
  },
  colorIndex: {
    fontWeight: 'bold',
    marginBottom: '4px',
    color: '#e94560',
  },
  colorValue: {
    color: '#888',
  },
  replaceInfo: {
    display: 'flex',
    flexDirection: 'column',
    gap: '8px',
  },
  replaceStep: {
    display: 'flex',
    alignItems: 'center',
    gap: '8px',
    fontSize: '12px',
    color: '#ccc',
  },
  miniSwatch: {
    width: '20px',
    height: '20px',
    borderRadius: '2px',
    border: '1px solid #555',
  },
  replaceHint: {
    fontSize: '11px',
    color: '#8892b0',
    fontStyle: 'italic',
  },
  cancelButton: {
    padding: '4px 8px',
    backgroundColor: '#444',
    color: 'white',
    border: 'none',
    borderRadius: '3px',
    cursor: 'pointer',
    fontSize: '11px',
    marginTop: '4px',
  },
};
