import React from 'react';
import { useArtShop } from './ArtShopContext';

export default function ArtShopHistory() {
  const { state, actions } = useArtShop();

  const canUndo = state.historyIndex >= 0;
  const canRedo = state.historyIndex < state.history.length - 1;

  return (
    <div style={styles.container}>
      <div style={styles.section}>
        <div style={styles.sectionTitle}>History</div>

        <div style={styles.buttons}>
          <button
            onClick={actions.undo}
            disabled={!canUndo}
            style={{
              ...styles.button,
              opacity: canUndo ? 1 : 0.4,
            }}
            title="Undo (Ctrl+Z)"
          >
            <span style={styles.buttonIcon}>↶</span>
            Undo
          </button>
          <button
            onClick={actions.redo}
            disabled={!canRedo}
            style={{
              ...styles.button,
              opacity: canRedo ? 1 : 0.4,
            }}
            title="Redo (Ctrl+Y)"
          >
            <span style={styles.buttonIcon}>↷</span>
            Redo
          </button>
        </div>

        <div style={styles.historyInfo}>
          {state.history.length} actions
          {state.historyIndex >= 0 && ` (at ${state.historyIndex + 1})`}
        </div>

        {/* History list */}
        <div style={styles.historyList}>
          {state.history.length === 0 ? (
            <div style={styles.emptyHistory}>No history yet</div>
          ) : (
            state.history.map((entry, index) => {
              const isCurrent = index === state.historyIndex;
              const isFuture = index > state.historyIndex;

              let description = '';
              if (entry.type === 'pixelsBatch') {
                description = `Draw (${entry.changes.length} pixels)`;
              } else if (entry.type === 'pixels') {
                description = 'Pixel change';
              } else if (entry.type === 'palette') {
                description = 'Palette edit';
              } else {
                description = entry.type;
              }

              return (
                <div
                  key={index}
                  style={{
                    ...styles.historyItem,
                    backgroundColor: isCurrent ? '#2a3f5f' : 'transparent',
                    opacity: isFuture ? 0.5 : 1,
                    borderLeft: isCurrent ? '3px solid #e94560' : '3px solid transparent',
                  }}
                >
                  <span style={styles.historyIndex}>#{index + 1}</span>
                  <span style={styles.historyDesc}>{description}</span>
                </div>
              );
            })
          )}
        </div>
      </div>

      {/* Clear history button */}
      {state.history.length > 0 && (
        <div style={styles.clearSection}>
          <button
            onClick={() => {
              if (window.confirm('Clear all history? This cannot be undone.')) {
                actions.clearHistory();
              }
            }}
            style={styles.clearButton}
          >
            Clear History
          </button>
        </div>
      )}
    </div>
  );
}

const styles = {
  container: {
    flex: 1,
    display: 'flex',
    flexDirection: 'column',
    overflow: 'hidden',
    borderTop: '1px solid #0f3460',
  },
  section: {
    flex: 1,
    padding: '12px',
    display: 'flex',
    flexDirection: 'column',
    overflow: 'hidden',
  },
  sectionTitle: {
    fontSize: '11px',
    fontWeight: 'bold',
    color: '#8892b0',
    textTransform: 'uppercase',
    marginBottom: '8px',
    letterSpacing: '0.5px',
  },
  buttons: {
    display: 'flex',
    gap: '6px',
    marginBottom: '10px',
  },
  button: {
    flex: 1,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    gap: '4px',
    padding: '8px',
    backgroundColor: '#2a2a4a',
    color: 'white',
    border: '1px solid #3a3a5a',
    borderRadius: '4px',
    cursor: 'pointer',
    fontSize: '11px',
    transition: 'all 0.15s',
  },
  buttonIcon: {
    fontSize: '14px',
  },
  historyInfo: {
    fontSize: '10px',
    color: '#666',
    marginBottom: '8px',
  },
  historyList: {
    flex: 1,
    overflowY: 'auto',
    backgroundColor: '#1a1a3a',
    borderRadius: '4px',
    maxHeight: '200px',
  },
  emptyHistory: {
    padding: '20px',
    textAlign: 'center',
    color: '#555',
    fontSize: '11px',
  },
  historyItem: {
    display: 'flex',
    alignItems: 'center',
    gap: '8px',
    padding: '6px 8px',
    fontSize: '11px',
    color: '#ccc',
    transition: 'background-color 0.1s',
  },
  historyIndex: {
    color: '#666',
    fontFamily: 'monospace',
    fontSize: '10px',
    minWidth: '24px',
  },
  historyDesc: {
    flex: 1,
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
  },
  clearSection: {
    padding: '8px 12px',
    borderTop: '1px solid #0f3460',
  },
  clearButton: {
    width: '100%',
    padding: '6px',
    backgroundColor: '#3a2a2a',
    color: '#f88',
    border: '1px solid #5a3a3a',
    borderRadius: '4px',
    cursor: 'pointer',
    fontSize: '11px',
  },
};
