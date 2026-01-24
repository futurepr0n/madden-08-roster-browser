import React, { useRef, useEffect, useState } from 'react';

const RawBitmapViewer = ({ base64Data, initialWidth = 256, initialHeight = 256 }) => {
    const canvasRef = useRef(null);
    const [width, setWidth] = useState(initialWidth);
    const [height, setHeight] = useState(initialHeight);
    const [stride, setStride] = useState(initialWidth * 4); // Guess 4 bytes per pixel (RGBA)
    const [offset, setOffset] = useState(0);
    const [pixelFormat, setPixelFormat] = useState('rgba'); // rgba, rgb, grayscale
    const [scale, setScale] = useState(1);

    const [rawData, setRawData] = useState(null);

    useEffect(() => {
        if (base64Data) {
            const binaryString = window.atob(base64Data);
            const len = binaryString.length;
            const bytes = new Uint8Array(len);
            for (let i = 0; i < len; i++) {
                bytes[i] = binaryString.charCodeAt(i);
            }
            setRawData(bytes);
        }
    }, [base64Data]);

    useEffect(() => {
        if (!rawData || !canvasRef.current) return;

        const ctx = canvasRef.current.getContext('2d');
        const imageData = ctx.createImageData(width, height);
        const data = imageData.data;

        // Fill with transparent black
        data.fill(0);

        let dataIndex = offset;

        for (let y = 0; y < height; y++) {
            for (let x = 0; x < width; x++) {
                if (dataIndex >= rawData.length) break;

                const i = (y * width + x) * 4;

                if (pixelFormat === 'rgba') {
                    // Expecting 4 bytes: R, G, B, A
                    if (dataIndex + 3 < rawData.length) {
                        data[i] = rawData[dataIndex];     // R
                        data[i + 1] = rawData[dataIndex + 1]; // G
                        data[i + 2] = rawData[dataIndex + 2]; // B
                        data[i + 3] = rawData[dataIndex + 3]; // A
                        dataIndex += 4;
                    }
                } else if (pixelFormat === 'rgb') {
                    // Expecting 3 bytes: R, G, B, alpha=255
                    if (dataIndex + 2 < rawData.length) {
                        data[i] = rawData[dataIndex];     // R
                        data[i + 1] = rawData[dataIndex + 1]; // G
                        data[i + 2] = rawData[dataIndex + 2]; // B
                        data[i + 3] = 255;                // A
                        dataIndex += 3;
                    }
                } else if (pixelFormat === 'grayscale') {
                    // Expecting 1 byte: L -> R=L, G=L, B=L, A=255
                    if (dataIndex < rawData.length) {
                        const val = rawData[dataIndex];
                        data[i] = val;
                        data[i + 1] = val;
                        data[i + 2] = val;
                        data[i + 3] = 255;
                        dataIndex += 1;
                    }
                } else if (pixelFormat === 'bgra') {
                    // B, G, R, A (common in windows bitmaps)
                    if (dataIndex + 3 < rawData.length) {
                        data[i] = rawData[dataIndex + 2];     // R
                        data[i + 1] = rawData[dataIndex + 1]; // G
                        data[i + 2] = rawData[dataIndex];     // B
                        data[i + 3] = rawData[dataIndex + 3]; // A
                        dataIndex += 4;
                    }
                }
            }
            // If stride is manual, skip bytes? 
            // Currently our loop assumes contiguous pixels. 
            // Implementing true stride usually means jumping dataIndex based on row start.
        }

        ctx.putImageData(imageData, 0, 0);

    }, [rawData, width, height, offset, pixelFormat]);

    if (!base64Data) return <div>No data loaded</div>;

    return (
        <div style={{ display: 'flex', gap: '20px', padding: '10px', border: '1px solid #ccc', marginTop: '10px' }}>
            <div>
                <canvas
                    ref={canvasRef}
                    width={width}
                    height={height}
                    style={{ border: '1px solid black', transform: `scale(${scale})`, transformOrigin: 'top left', imageRendering: 'pixelated' }}
                />
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: '10px', minWidth: '200px' }}>
                <label>
                    Width: <input type="number" value={width} onChange={e => setWidth(parseInt(e.target.value))} />
                </label>
                <label>
                    Height: <input type="number" value={height} onChange={e => setHeight(parseInt(e.target.value))} />
                </label>
                <label>
                    Offset (Header Skip): <input type="number" value={offset} onChange={e => setOffset(parseInt(e.target.value))} />
                </label>
                <label>
                    Format:
                    <select value={pixelFormat} onChange={e => setPixelFormat(e.target.value)}>
                        <option value="rgba">RGBA (32-bit)</option>
                        <option value="bgra">BGRA (32-bit)</option>
                        <option value="rgb">RGB (24-bit)</option>
                        <option value="grayscale">Grayscale (8-bit)</option>
                    </select>
                </label>
                <label>
                    Zoom: <input type="range" min="1" max="10" value={scale} onChange={e => setScale(parseInt(e.target.value))} /> {scale}x
                </label>
                <div style={{ fontSize: '0.8em', color: '#666' }}>
                    Total Data Size: {rawData ? rawData.length : 0} bytes
                </div>
            </div>
        </div>
    );
};

export default RawBitmapViewer;
