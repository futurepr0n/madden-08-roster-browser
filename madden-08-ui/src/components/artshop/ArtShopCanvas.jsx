import React, { useRef, useEffect, useState, useCallback } from 'react';
import { useArtShop } from './ArtShopContext';

export default function ArtShopCanvas() {
  const { state, actions } = useArtShop();
  const canvasRef = useRef(null);
  const containerRef = useRef(null);
  const [isDrawing, setIsDrawing] = useState(false);
  const [lastPos, setLastPos] = useState(null);
  const [isPanning, setIsPanning] = useState(false);
  const [panStart, setPanStart] = useState({ x: 0, y: 0 });

  // Track pixels changed during a stroke for batch history
  const strokeChanges = useRef([]);

  // Render the canvas
  const renderCanvas = useCallback(() => {
    const canvas = canvasRef.current;
    if (!canvas || !state.pixels || !state.palette) return;

    const ctx = canvas.getContext('2d');
    const { width, height, pixels, palette, zoom, panX, panY, showGrid } = state;

    // Clear canvas
    ctx.fillStyle = '#1a1a2e';
    ctx.fillRect(0, 0, canvas.width, canvas.height);

    // Create ImageData for the image
    const imageData = ctx.createImageData(width, height);
    for (let i = 0; i < width * height; i++) {
      const colorIdx = pixels[i];
      const color = palette[colorIdx];
      imageData.data[i * 4] = color.r;
      imageData.data[i * 4 + 1] = color.g;
      imageData.data[i * 4 + 2] = color.b;
      imageData.data[i * 4 + 3] = color.a;
    }

    // Create temporary canvas for scaling
    const tempCanvas = document.createElement('canvas');
    tempCanvas.width = width;
    tempCanvas.height = height;
    const tempCtx = tempCanvas.getContext('2d');
    tempCtx.putImageData(imageData, 0, 0);

    // Calculate position centered with zoom and pan
    const scaledWidth = width * zoom;
    const scaledHeight = height * zoom;
    const centerX = (canvas.width - scaledWidth) / 2 + panX;
    const centerY = (canvas.height - scaledHeight) / 2 + panY;

    // Disable image smoothing for pixel-perfect rendering
    ctx.imageSmoothingEnabled = false;

    // Draw the scaled image
    ctx.drawImage(tempCanvas, centerX, centerY, scaledWidth, scaledHeight);

    // Draw grid overlay if enabled and zoomed in enough
    if (showGrid && zoom >= 4) {
      ctx.strokeStyle = 'rgba(255, 255, 255, 0.15)';
      ctx.lineWidth = 1;

      // Vertical lines
      for (let x = 0; x <= width; x++) {
        const screenX = centerX + x * zoom;
        ctx.beginPath();
        ctx.moveTo(screenX, centerY);
        ctx.lineTo(screenX, centerY + scaledHeight);
        ctx.stroke();
      }

      // Horizontal lines
      for (let y = 0; y <= height; y++) {
        const screenY = centerY + y * zoom;
        ctx.beginPath();
        ctx.moveTo(centerX, screenY);
        ctx.lineTo(centerX + scaledWidth, screenY);
        ctx.stroke();
      }
    }

    // Draw brush preview
    if (lastPos && state.currentTool !== 'eyedropper') {
      const { x, y } = lastPos;
      if (x >= 0 && x < width && y >= 0 && y < height) {
        const previewColor = palette[state.selectedColorIndex];
        const size = state.brushSize;

        ctx.strokeStyle = `rgba(${previewColor.r}, ${previewColor.g}, ${previewColor.b}, 0.8)`;
        ctx.lineWidth = 2;

        const startX = Math.floor(x - (size - 1) / 2);
        const startY = Math.floor(y - (size - 1) / 2);
        const rectX = centerX + startX * zoom;
        const rectY = centerY + startY * zoom;

        ctx.strokeRect(rectX, rectY, size * zoom, size * zoom);
      }
    }
  }, [state, lastPos]);

  // Set up canvas resize
  useEffect(() => {
    const container = containerRef.current;
    const canvas = canvasRef.current;
    if (!container || !canvas) return;

    const resizeObserver = new ResizeObserver(() => {
      canvas.width = container.clientWidth;
      canvas.height = container.clientHeight;
      renderCanvas();
    });

    resizeObserver.observe(container);
    return () => resizeObserver.disconnect();
  }, [renderCanvas]);

  // Re-render when state changes
  useEffect(() => {
    renderCanvas();
  }, [renderCanvas]);

  // Convert screen coordinates to image coordinates
  const screenToImage = useCallback((screenX, screenY) => {
    const canvas = canvasRef.current;
    if (!canvas || state.width === 0) return null;

    const rect = canvas.getBoundingClientRect();
    const canvasX = screenX - rect.left;
    const canvasY = screenY - rect.top;

    const scaledWidth = state.width * state.zoom;
    const scaledHeight = state.height * state.zoom;
    const centerX = (canvas.width - scaledWidth) / 2 + state.panX;
    const centerY = (canvas.height - scaledHeight) / 2 + state.panY;

    const imageX = Math.floor((canvasX - centerX) / state.zoom);
    const imageY = Math.floor((canvasY - centerY) / state.zoom);

    return { x: imageX, y: imageY };
  }, [state.width, state.height, state.zoom, state.panX, state.panY]);

  // Draw at position with current tool
  const drawAt = useCallback((x, y) => {
    const { width, height, currentTool, brushSize, selectedColorIndex, pixels } = state;

    if (x < 0 || x >= width || y < 0 || y >= height) return;

    const changes = [];
    const halfSize = Math.floor((brushSize - 1) / 2);

    if (currentTool === 'brush' || currentTool === 'eraser') {
      const colorToUse = currentTool === 'eraser' ? 0 : selectedColorIndex;

      for (let dy = -halfSize; dy <= halfSize; dy++) {
        for (let dx = -halfSize; dx <= halfSize; dx++) {
          const px = x + dx;
          const py = y + dy;

          if (px >= 0 && px < width && py >= 0 && py < height) {
            const idx = py * width + px;
            const before = pixels[idx];
            if (before !== colorToUse) {
              changes.push({ x: px, y: py, colorIndex: colorToUse, before, after: colorToUse });
            }
          }
        }
      }

      if (changes.length > 0) {
        actions.setPixelsBatch(changes);
        strokeChanges.current.push(...changes);
      }
    }
  }, [state, actions]);

  // Line drawing (Bresenham) for smooth strokes
  const drawLine = useCallback((x0, y0, x1, y1) => {
    const dx = Math.abs(x1 - x0);
    const dy = Math.abs(y1 - y0);
    const sx = x0 < x1 ? 1 : -1;
    const sy = y0 < y1 ? 1 : -1;
    let err = dx - dy;

    let x = x0;
    let y = y0;

    while (true) {
      drawAt(x, y);

      if (x === x1 && y === y1) break;
      const e2 = 2 * err;
      if (e2 > -dy) {
        err -= dy;
        x += sx;
      }
      if (e2 < dx) {
        err += dx;
        y += sy;
      }
    }
  }, [drawAt]);

  // Flood fill algorithm
  const floodFill = useCallback((startX, startY, targetIndex, fillIndex) => {
    const { width, height, pixels } = state;
    if (startX < 0 || startX >= width || startY < 0 || startY >= height) return;

    const startIdx = startY * width + startX;
    if (pixels[startIdx] !== targetIndex || targetIndex === fillIndex) return;

    const changes = [];
    const stack = [[startX, startY]];
    const visited = new Set();

    while (stack.length > 0) {
      const [x, y] = stack.pop();
      const key = `${x},${y}`;

      if (visited.has(key)) continue;
      if (x < 0 || x >= width || y < 0 || y >= height) continue;

      const idx = y * width + x;
      if (pixels[idx] !== targetIndex) continue;

      visited.add(key);
      changes.push({ x, y, colorIndex: fillIndex, before: targetIndex, after: fillIndex });

      stack.push([x + 1, y]);
      stack.push([x - 1, y]);
      stack.push([x, y + 1]);
      stack.push([x, y - 1]);
    }

    if (changes.length > 0) {
      // Save undo state
      actions.pushHistory({
        type: 'pixelsBatch',
        changes: changes,
      });
      actions.setPixelsBatch(changes);
    }
  }, [state, actions]);

  // Color replace (global)
  const colorReplace = useCallback((fromIndex, toIndex) => {
    const { width, height, pixels } = state;
    if (fromIndex === toIndex) return;

    const changes = [];
    for (let y = 0; y < height; y++) {
      for (let x = 0; x < width; x++) {
        const idx = y * width + x;
        if (pixels[idx] === fromIndex) {
          changes.push({ x, y, colorIndex: toIndex, before: fromIndex, after: toIndex });
        }
      }
    }

    if (changes.length > 0) {
      actions.pushHistory({
        type: 'pixelsBatch',
        changes: changes,
      });
      actions.setPixelsBatch(changes);
    }
  }, [state, actions]);

  // Handle mouse down
  const handleMouseDown = useCallback((e) => {
    if (e.button === 1 || (e.button === 0 && e.altKey)) {
      // Middle click or Alt+click to pan
      setIsPanning(true);
      setPanStart({ x: e.clientX - state.panX, y: e.clientY - state.panY });
      return;
    }

    if (e.button !== 0) return;

    const pos = screenToImage(e.clientX, e.clientY);
    if (!pos) return;

    const { x, y } = pos;
    const { width, height, currentTool, pixels, selectedColorIndex, replaceFromIndex } = state;

    if (x < 0 || x >= width || y < 0 || y >= height) return;

    if (currentTool === 'eyedropper') {
      const idx = y * width + x;
      actions.setSelectedColor(pixels[idx]);
    } else if (currentTool === 'fill') {
      const idx = y * width + x;
      floodFill(x, y, pixels[idx], selectedColorIndex);
    } else if (currentTool === 'colorReplace') {
      const idx = y * width + x;
      const clickedIndex = pixels[idx];

      if (replaceFromIndex === null) {
        // First click - select the color to replace
        actions.setReplaceFrom(clickedIndex);
      } else {
        // Second click - replace with selected color
        colorReplace(replaceFromIndex, selectedColorIndex);
        actions.setReplaceFrom(null);
      }
    } else if (currentTool === 'brush' || currentTool === 'eraser') {
      setIsDrawing(true);
      strokeChanges.current = [];
      drawAt(x, y);
      setLastPos({ x, y });
    }
  }, [state, screenToImage, actions, floodFill, colorReplace, drawAt]);

  // Handle mouse move
  const handleMouseMove = useCallback((e) => {
    const pos = screenToImage(e.clientX, e.clientY);

    if (isPanning) {
      actions.setPan(e.clientX - panStart.x, e.clientY - panStart.y);
      return;
    }

    if (pos) {
      setLastPos(pos);

      if (isDrawing && (state.currentTool === 'brush' || state.currentTool === 'eraser')) {
        if (lastPos) {
          drawLine(lastPos.x, lastPos.y, pos.x, pos.y);
        } else {
          drawAt(pos.x, pos.y);
        }
      }
    }
  }, [isPanning, panStart, actions, isDrawing, state.currentTool, lastPos, screenToImage, drawLine, drawAt]);

  // Handle mouse up
  const handleMouseUp = useCallback(() => {
    if (isPanning) {
      setIsPanning(false);
      return;
    }

    if (isDrawing && strokeChanges.current.length > 0) {
      // Push combined stroke to history
      actions.pushHistory({
        type: 'pixelsBatch',
        changes: strokeChanges.current,
      });
      strokeChanges.current = [];
    }
    setIsDrawing(false);
  }, [isPanning, isDrawing, actions]);

  // Handle mouse leave
  const handleMouseLeave = useCallback(() => {
    setLastPos(null);
    if (isDrawing && strokeChanges.current.length > 0) {
      actions.pushHistory({
        type: 'pixelsBatch',
        changes: strokeChanges.current,
      });
      strokeChanges.current = [];
    }
    setIsDrawing(false);
    setIsPanning(false);
  }, [isDrawing, actions]);

  // Handle wheel for zoom
  const handleWheel = useCallback((e) => {
    e.preventDefault();
    const delta = e.deltaY > 0 ? 0.8 : 1.25;
    actions.setZoom(state.zoom * delta);
  }, [state.zoom, actions]);

  // Zoom controls
  const handleZoomIn = () => actions.setZoom(state.zoom * 1.5);
  const handleZoomOut = () => actions.setZoom(state.zoom / 1.5);
  const handleZoomFit = () => {
    const canvas = canvasRef.current;
    if (!canvas || state.width === 0) return;

    const scaleX = (canvas.width - 40) / state.width;
    const scaleY = (canvas.height - 40) / state.height;
    actions.setZoom(Math.min(scaleX, scaleY));
    actions.setPan(0, 0);
  };
  const handleZoom100 = () => {
    actions.setZoom(1);
    actions.setPan(0, 0);
  };

  const getCursor = () => {
    switch (state.currentTool) {
      case 'eyedropper':
        return 'crosshair';
      case 'fill':
        return 'cell';
      case 'colorReplace':
        return state.replaceFromIndex !== null ? 'copy' : 'crosshair';
      default:
        return isPanning ? 'grabbing' : 'default';
    }
  };

  return (
    <div ref={containerRef} style={styles.container}>
      <canvas
        ref={canvasRef}
        style={{ ...styles.canvas, cursor: getCursor() }}
        onMouseDown={handleMouseDown}
        onMouseMove={handleMouseMove}
        onMouseUp={handleMouseUp}
        onMouseLeave={handleMouseLeave}
        onWheel={handleWheel}
        onContextMenu={(e) => e.preventDefault()}
      />

      {/* Zoom controls overlay */}
      <div style={styles.zoomControls}>
        <button onClick={handleZoomOut} style={styles.zoomButton} title="Zoom Out">-</button>
        <span style={styles.zoomLevel}>{Math.round(state.zoom * 100)}%</span>
        <button onClick={handleZoomIn} style={styles.zoomButton} title="Zoom In">+</button>
        <button onClick={handleZoomFit} style={styles.zoomButton} title="Fit to Window">Fit</button>
        <button onClick={handleZoom100} style={styles.zoomButton} title="100%">1:1</button>
        <button
          onClick={actions.toggleGrid}
          style={{
            ...styles.zoomButton,
            backgroundColor: state.showGrid ? '#4caf50' : '#333',
          }}
          title="Toggle Grid"
        >
          Grid
        </button>
      </div>

      {/* Color replace hint */}
      {state.currentTool === 'colorReplace' && state.replaceFromIndex !== null && (
        <div style={styles.replaceHint}>
          Click to replace palette index {state.replaceFromIndex} with selected color ({state.selectedColorIndex})
        </div>
      )}
    </div>
  );
}

const styles = {
  container: {
    width: '100%',
    height: '100%',
    position: 'relative',
    overflow: 'hidden',
  },
  canvas: {
    width: '100%',
    height: '100%',
    imageRendering: 'pixelated',
  },
  zoomControls: {
    position: 'absolute',
    bottom: '10px',
    left: '50%',
    transform: 'translateX(-50%)',
    display: 'flex',
    gap: '5px',
    backgroundColor: 'rgba(22, 33, 62, 0.9)',
    padding: '6px 10px',
    borderRadius: '6px',
    alignItems: 'center',
  },
  zoomButton: {
    padding: '4px 10px',
    backgroundColor: '#333',
    color: 'white',
    border: 'none',
    borderRadius: '3px',
    cursor: 'pointer',
    fontSize: '12px',
  },
  zoomLevel: {
    color: 'white',
    fontSize: '12px',
    fontFamily: 'monospace',
    minWidth: '50px',
    textAlign: 'center',
  },
  replaceHint: {
    position: 'absolute',
    top: '10px',
    left: '50%',
    transform: 'translateX(-50%)',
    backgroundColor: 'rgba(233, 69, 96, 0.9)',
    color: 'white',
    padding: '8px 16px',
    borderRadius: '4px',
    fontSize: '12px',
  },
};
