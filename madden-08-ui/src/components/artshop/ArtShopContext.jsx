import React, { createContext, useContext, useReducer, useCallback } from 'react';

// Initial state for the Art Shop
const initialState = {
  // Image data (indexed P8 format)
  pixels: null,           // Uint8Array of palette indices
  palette: null,          // Array of 256 {r, g, b, a} colors
  width: 0,
  height: 0,

  // Source info
  datFileName: '',
  entryIndex: -1,
  originalPngBase64: '',

  // Tool state
  currentTool: 'brush',   // 'brush' | 'eyedropper' | 'fill' | 'colorReplace' | 'eraser'
  brushSize: 1,
  selectedColorIndex: 0,  // Currently selected palette slot
  replaceFromIndex: null, // For color replace tool

  // Canvas view state
  zoom: 1,
  panX: 0,
  panY: 0,
  showGrid: false,

  // History for undo/redo
  history: [],
  historyIndex: -1,
  maxHistorySize: 50,

  // UI state
  isLoading: false,
  isSaving: false,
  isDirty: false,
  error: null,

  // Overlay (for blending)
  overlayImage: null,
  overlayOpacity: 0.5,
  overlayX: 0,
  overlayY: 0,
};

// Action types
const ActionTypes = {
  // Image loading
  SET_IMAGE: 'SET_IMAGE',
  SET_LOADING: 'SET_LOADING',
  SET_ERROR: 'SET_ERROR',

  // Pixel editing
  SET_PIXELS: 'SET_PIXELS',
  SET_PIXEL: 'SET_PIXEL',
  SET_PIXELS_BATCH: 'SET_PIXELS_BATCH',

  // Palette editing
  SET_PALETTE_COLOR: 'SET_PALETTE_COLOR',
  SET_PALETTE: 'SET_PALETTE',

  // Tool state
  SET_TOOL: 'SET_TOOL',
  SET_BRUSH_SIZE: 'SET_BRUSH_SIZE',
  SET_SELECTED_COLOR: 'SET_SELECTED_COLOR',
  SET_REPLACE_FROM: 'SET_REPLACE_FROM',

  // Canvas view
  SET_ZOOM: 'SET_ZOOM',
  SET_PAN: 'SET_PAN',
  TOGGLE_GRID: 'TOGGLE_GRID',

  // History
  PUSH_HISTORY: 'PUSH_HISTORY',
  UNDO: 'UNDO',
  REDO: 'REDO',
  CLEAR_HISTORY: 'CLEAR_HISTORY',

  // Save state
  SET_SAVING: 'SET_SAVING',
  MARK_CLEAN: 'MARK_CLEAN',

  // Overlay
  SET_OVERLAY: 'SET_OVERLAY',
  CLEAR_OVERLAY: 'CLEAR_OVERLAY',
  SET_OVERLAY_POSITION: 'SET_OVERLAY_POSITION',
  SET_OVERLAY_OPACITY: 'SET_OVERLAY_OPACITY',

  // Reset
  RESET: 'RESET',
};

// Reducer
function artShopReducer(state, action) {
  switch (action.type) {
    case ActionTypes.SET_IMAGE:
      return {
        ...state,
        pixels: action.payload.pixels,
        palette: action.payload.palette,
        width: action.payload.width,
        height: action.payload.height,
        datFileName: action.payload.datFileName,
        entryIndex: action.payload.entryIndex,
        originalPngBase64: action.payload.originalPngBase64 || '',
        isLoading: false,
        isDirty: false,
        error: null,
        history: [],
        historyIndex: -1,
      };

    case ActionTypes.SET_LOADING:
      return { ...state, isLoading: action.payload };

    case ActionTypes.SET_ERROR:
      return { ...state, error: action.payload, isLoading: false };

    case ActionTypes.SET_PIXELS:
      return { ...state, pixels: action.payload, isDirty: true };

    case ActionTypes.SET_PIXEL: {
      if (!state.pixels) return state;
      const { x, y, colorIndex } = action.payload;
      const idx = y * state.width + x;
      if (idx < 0 || idx >= state.pixels.length) return state;
      const newPixels = new Uint8Array(state.pixels);
      newPixels[idx] = colorIndex;
      return { ...state, pixels: newPixels, isDirty: true };
    }

    case ActionTypes.SET_PIXELS_BATCH: {
      if (!state.pixels) return state;
      const newPixels = new Uint8Array(state.pixels);
      for (const { x, y, colorIndex } of action.payload) {
        const idx = y * state.width + x;
        if (idx >= 0 && idx < newPixels.length) {
          newPixels[idx] = colorIndex;
        }
      }
      return { ...state, pixels: newPixels, isDirty: true };
    }

    case ActionTypes.SET_PALETTE_COLOR: {
      if (!state.palette) return state;
      const { index, color } = action.payload;
      const newPalette = [...state.palette];
      newPalette[index] = { ...color };
      return { ...state, palette: newPalette, isDirty: true };
    }

    case ActionTypes.SET_PALETTE:
      return { ...state, palette: action.payload, isDirty: true };

    case ActionTypes.SET_TOOL:
      return { ...state, currentTool: action.payload };

    case ActionTypes.SET_BRUSH_SIZE:
      return { ...state, brushSize: Math.max(1, Math.min(32, action.payload)) };

    case ActionTypes.SET_SELECTED_COLOR:
      return { ...state, selectedColorIndex: action.payload };

    case ActionTypes.SET_REPLACE_FROM:
      return { ...state, replaceFromIndex: action.payload };

    case ActionTypes.SET_ZOOM:
      return { ...state, zoom: Math.max(0.25, Math.min(32, action.payload)) };

    case ActionTypes.SET_PAN:
      return { ...state, panX: action.payload.x, panY: action.payload.y };

    case ActionTypes.TOGGLE_GRID:
      return { ...state, showGrid: !state.showGrid };

    case ActionTypes.PUSH_HISTORY: {
      // Trim redo stack when pushing new history
      const newHistory = state.history.slice(0, state.historyIndex + 1);
      newHistory.push(action.payload);
      // Limit history size
      if (newHistory.length > state.maxHistorySize) {
        newHistory.shift();
      }
      return {
        ...state,
        history: newHistory,
        historyIndex: newHistory.length - 1,
      };
    }

    case ActionTypes.UNDO: {
      if (state.historyIndex < 0) return state;
      const historyEntry = state.history[state.historyIndex];
      let newState = { ...state, historyIndex: state.historyIndex - 1, isDirty: true };

      // Apply the undo (restore previous state)
      if (historyEntry.type === 'pixels') {
        newState.pixels = new Uint8Array(historyEntry.before);
      } else if (historyEntry.type === 'palette') {
        newState.palette = JSON.parse(JSON.stringify(historyEntry.before));
      } else if (historyEntry.type === 'pixelsBatch') {
        const restoredPixels = new Uint8Array(state.pixels);
        for (const { x, y, before } of historyEntry.changes) {
          const idx = y * state.width + x;
          if (idx >= 0 && idx < restoredPixels.length) {
            restoredPixels[idx] = before;
          }
        }
        newState.pixels = restoredPixels;
      }
      return newState;
    }

    case ActionTypes.REDO: {
      if (state.historyIndex >= state.history.length - 1) return state;
      const historyEntry = state.history[state.historyIndex + 1];
      let newState = { ...state, historyIndex: state.historyIndex + 1, isDirty: true };

      // Apply the redo (restore the 'after' state)
      if (historyEntry.type === 'pixels') {
        newState.pixels = new Uint8Array(historyEntry.after);
      } else if (historyEntry.type === 'palette') {
        newState.palette = JSON.parse(JSON.stringify(historyEntry.after));
      } else if (historyEntry.type === 'pixelsBatch') {
        const restoredPixels = new Uint8Array(state.pixels);
        for (const { x, y, after } of historyEntry.changes) {
          const idx = y * state.width + x;
          if (idx >= 0 && idx < restoredPixels.length) {
            restoredPixels[idx] = after;
          }
        }
        newState.pixels = restoredPixels;
      }
      return newState;
    }

    case ActionTypes.CLEAR_HISTORY:
      return { ...state, history: [], historyIndex: -1 };

    case ActionTypes.SET_SAVING:
      return { ...state, isSaving: action.payload };

    case ActionTypes.MARK_CLEAN:
      return { ...state, isDirty: false };

    case ActionTypes.SET_OVERLAY:
      return {
        ...state,
        overlayImage: action.payload,
        overlayX: 0,
        overlayY: 0,
      };

    case ActionTypes.CLEAR_OVERLAY:
      return {
        ...state,
        overlayImage: null,
        overlayX: 0,
        overlayY: 0,
      };

    case ActionTypes.SET_OVERLAY_POSITION:
      return {
        ...state,
        overlayX: action.payload.x,
        overlayY: action.payload.y,
      };

    case ActionTypes.SET_OVERLAY_OPACITY:
      return { ...state, overlayOpacity: action.payload };

    case ActionTypes.RESET:
      return { ...initialState };

    default:
      return state;
  }
}

// Context
const ArtShopContext = createContext(null);

// Provider component
export function ArtShopProvider({ children }) {
  const [state, dispatch] = useReducer(artShopReducer, initialState);

  // Helper to convert PNG base64 to indexed pixels + palette
  const loadFromPng = useCallback(async (pngBase64, palette, width, height) => {
    return new Promise((resolve, reject) => {
      const img = new Image();
      img.onload = () => {
        const canvas = document.createElement('canvas');
        canvas.width = width;
        canvas.height = height;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(img, 0, 0);

        const imageData = ctx.getImageData(0, 0, width, height);
        const pixels = new Uint8Array(width * height);

        // Build palette lookup for fast matching
        const paletteMap = new Map();
        for (let i = 0; i < palette.length; i++) {
          const key = `${palette[i].r},${palette[i].g},${palette[i].b}`;
          if (!paletteMap.has(key)) {
            paletteMap.set(key, i);
          }
        }

        // Map each pixel to nearest palette index
        for (let i = 0; i < width * height; i++) {
          const r = imageData.data[i * 4];
          const g = imageData.data[i * 4 + 1];
          const b = imageData.data[i * 4 + 2];

          const key = `${r},${g},${b}`;
          if (paletteMap.has(key)) {
            pixels[i] = paletteMap.get(key);
          } else {
            // Find closest color
            pixels[i] = findClosestPaletteIndex(r, g, b, palette);
          }
        }

        resolve(pixels);
      };
      img.onerror = () => reject(new Error('Failed to load image'));
      img.src = `data:image/png;base64,${pngBase64}`;
    });
  }, []);

  // Action creators
  const actions = {
    setImage: (data) => dispatch({ type: ActionTypes.SET_IMAGE, payload: data }),
    setLoading: (loading) => dispatch({ type: ActionTypes.SET_LOADING, payload: loading }),
    setError: (error) => dispatch({ type: ActionTypes.SET_ERROR, payload: error }),

    setPixels: (pixels) => dispatch({ type: ActionTypes.SET_PIXELS, payload: pixels }),
    setPixel: (x, y, colorIndex) => dispatch({ type: ActionTypes.SET_PIXEL, payload: { x, y, colorIndex } }),
    setPixelsBatch: (changes) => dispatch({ type: ActionTypes.SET_PIXELS_BATCH, payload: changes }),

    setPaletteColor: (index, color) => dispatch({ type: ActionTypes.SET_PALETTE_COLOR, payload: { index, color } }),
    setPalette: (palette) => dispatch({ type: ActionTypes.SET_PALETTE, payload: palette }),

    setTool: (tool) => dispatch({ type: ActionTypes.SET_TOOL, payload: tool }),
    setBrushSize: (size) => dispatch({ type: ActionTypes.SET_BRUSH_SIZE, payload: size }),
    setSelectedColor: (index) => dispatch({ type: ActionTypes.SET_SELECTED_COLOR, payload: index }),
    setReplaceFrom: (index) => dispatch({ type: ActionTypes.SET_REPLACE_FROM, payload: index }),

    setZoom: (zoom) => dispatch({ type: ActionTypes.SET_ZOOM, payload: zoom }),
    setPan: (x, y) => dispatch({ type: ActionTypes.SET_PAN, payload: { x, y } }),
    toggleGrid: () => dispatch({ type: ActionTypes.TOGGLE_GRID }),

    pushHistory: (entry) => dispatch({ type: ActionTypes.PUSH_HISTORY, payload: entry }),
    undo: () => dispatch({ type: ActionTypes.UNDO }),
    redo: () => dispatch({ type: ActionTypes.REDO }),
    clearHistory: () => dispatch({ type: ActionTypes.CLEAR_HISTORY }),

    setSaving: (saving) => dispatch({ type: ActionTypes.SET_SAVING, payload: saving }),
    markClean: () => dispatch({ type: ActionTypes.MARK_CLEAN }),

    setOverlay: (imageData) => dispatch({ type: ActionTypes.SET_OVERLAY, payload: imageData }),
    clearOverlay: () => dispatch({ type: ActionTypes.CLEAR_OVERLAY }),
    setOverlayPosition: (x, y) => dispatch({ type: ActionTypes.SET_OVERLAY_POSITION, payload: { x, y } }),
    setOverlayOpacity: (opacity) => dispatch({ type: ActionTypes.SET_OVERLAY_OPACITY, payload: opacity }),

    reset: () => dispatch({ type: ActionTypes.RESET }),

    loadFromPng,
  };

  return (
    <ArtShopContext.Provider value={{ state, actions, dispatch }}>
      {children}
    </ArtShopContext.Provider>
  );
}

// Hook for using the context
export function useArtShop() {
  const context = useContext(ArtShopContext);
  if (!context) {
    throw new Error('useArtShop must be used within an ArtShopProvider');
  }
  return context;
}

// Helper: Find closest palette index for a color
function findClosestPaletteIndex(r, g, b, palette) {
  let minDist = Infinity;
  let closestIndex = 0;

  for (let i = 0; i < palette.length; i++) {
    const pr = palette[i].r;
    const pg = palette[i].g;
    const pb = palette[i].b;

    // Euclidean distance in RGB space
    const dist = (r - pr) ** 2 + (g - pg) ** 2 + (b - pb) ** 2;

    if (dist < minDist) {
      minDist = dist;
      closestIndex = i;
    }

    if (dist === 0) break; // Exact match
  }

  return closestIndex;
}

export { ActionTypes };
