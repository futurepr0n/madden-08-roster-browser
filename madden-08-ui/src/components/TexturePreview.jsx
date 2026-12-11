import React, { useState, useEffect } from 'react';
import { terfApi } from '../api';

/**
 * TexturePreview - Displays EA P8 / MMAP texture entries as inline images.
 * Calls the backend preview endpoint for server-side PNG conversion.
 *
 * Props:
 * - entryIndex: The TERF entry index to preview
 * - width: Known image width (optional, for display)
 * - height: Known image height (optional, for display)
 * - maxDisplaySize: Max CSS display size in pixels (default 128)
 */
export function TexturePreview({ entryIndex, width, height, maxDisplaySize = 128 }) {
    const [preview, setPreview] = useState(null);
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState(null);

    useEffect(() => {
        if (entryIndex == null) return;

        let cancelled = false;
        setLoading(true);
        setError(null);

        terfApi.getEntryPreview(entryIndex)
            .then(data => {
                if (!cancelled) {
                    setPreview(data);
                    setLoading(false);
                }
            })
            .catch(err => {
                if (!cancelled) {
                    setError(err.message);
                    setLoading(false);
                }
            });

        return () => { cancelled = true; };
    }, [entryIndex]);

    if (loading) {
        return (
            <div style={{
                width: maxDisplaySize,
                height: maxDisplaySize,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                background: 'rgba(100, 100, 100, 0.1)',
                borderRadius: '4px',
                fontSize: '0.75rem',
                color: 'var(--text-muted)'
            }}>
                Loading...
            </div>
        );
    }

    if (error) {
        return (
            <div style={{
                width: maxDisplaySize,
                height: maxDisplaySize,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                background: 'rgba(200, 50, 50, 0.1)',
                borderRadius: '4px',
                fontSize: '0.7rem',
                color: '#f88',
                padding: '0.25rem',
                textAlign: 'center'
            }}>
                Preview failed
            </div>
        );
    }

    if (!preview?.preview) {
        return (
            <div style={{
                width: maxDisplaySize,
                height: maxDisplaySize,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                background: 'rgba(100, 100, 100, 0.1)',
                borderRadius: '4px',
                fontSize: '0.7rem',
                color: 'var(--text-muted)',
                padding: '0.25rem',
                textAlign: 'center'
            }}>
                {preview?.format || 'No preview'}
            </div>
        );
    }

    return (
        <div style={{ display: 'inline-block' }}>
            <img
                src={`data:image/png;base64,${preview.preview}`}
                alt={`Entry ${entryIndex}`}
                style={{
                    maxWidth: maxDisplaySize,
                    maxHeight: maxDisplaySize,
                    borderRadius: '4px',
                    imageRendering: (preview.width || width || 0) <= 96 ? 'pixelated' : 'auto'
                }}
            />
            <div style={{
                fontSize: '0.65rem',
                color: 'var(--text-muted)',
                textAlign: 'center',
                marginTop: '0.125rem'
            }}>
                {preview.width}x{preview.height} {preview.pixelFormat}
            </div>
        </div>
    );
}

export default TexturePreview;
