import React, { useEffect, useState } from 'react';

const DebugEntries = () => {
    const [data, setData] = useState(null);
    const [error, setError] = useState(null);
    const [loading, setLoading] = useState(true);

    useEffect(() => {
        const fetchData = async () => {
            try {
                const res = await fetch('/api/files/debug/entries');
                if (!res.ok) {
                    const text = await res.text();
                    throw new Error(text || res.statusText);
                }
                const json = await res.json();
                setData(json);
            } catch (err) {
                setError(err.message);
            } finally {
                setLoading(false);
            }
        };

        fetchData();
    }, []);

    if (loading) return <div style={{ padding: '20px' }}>Loading debug info...</div>;
    if (error) return <div style={{ padding: '20px', color: 'red' }}>Error: {error}</div>;
    if (!data) return null;

    return (
        <div style={{ padding: '20px' }}>
            <h1>Debug Terf Entries</h1>

            <div style={{ display: 'flex', gap: '20px', marginBottom: '20px' }}>
                <div style={{ padding: '15px', background: '#f5f5f5', borderRadius: '8px' }}>
                    <strong>Total TERF Entries:</strong> {data.totalTerfEntries}
                </div>
                <div style={{ padding: '15px', background: '#e8f5e9', borderRadius: '8px' }}>
                    <strong>Valid Logos Found:</strong> {data.totalValidLogos}
                </div>
            </div>

            <h3>First 20 Entries (Raw Data Check)</h3>
            <table style={{ width: '100%', borderCollapse: 'collapse', border: '1px solid #ccc' }}>
                <thead>
                    <tr style={{ background: '#eee', textAlign: 'left' }}>
                        <th style={{ padding: '8px', border: '1px solid #ddd' }}>Index</th>
                        <th style={{ padding: '8px', border: '1px solid #ddd' }}>Size</th>
                        <th style={{ padding: '8px', border: '1px solid #ddd' }}>First 16 Bytes (Hex)</th>
                        <th style={{ padding: '8px', border: '1px solid #ddd' }}>Signatures</th>
                        <th style={{ padding: '8px', border: '1px solid #ddd' }}>DDS Error</th>
                        <th style={{ padding: '8px', border: '1px solid #ddd' }}>Valid Logo?</th>
                    </tr>
                </thead>
                <tbody>
                    {data.debugFirst20.map((entry) => (
                        <tr key={entry.index}>
                            <td style={{ padding: '8px', border: '1px solid #ddd' }}>{entry.index}</td>
                            <td style={{ padding: '8px', border: '1px solid #ddd' }}>{entry.size}</td>
                            <td style={{ padding: '8px', border: '1px solid #ddd', fontFamily: 'monospace' }}>
                                {entry.first16Bytes}
                            </td>
                            <td style={{ padding: '8px', border: '1px solid #ddd' }}>
                                {entry.hasFSH && <span style={{ marginRight: '5px', padding: '2px 5px', background: '#e3f2fd', fontSize: '12px' }}>FSH</span>}
                                {entry.hasDDS && <span style={{ padding: '2px 5px', background: '#fce4ec', fontSize: '12px' }}>DDS</span>}
                                {!entry.hasFSH && !entry.hasDDS && <span style={{ color: '#999' }}>-</span>}
                            </td>
                            <td style={{ padding: '8px', border: '1px solid #ddd', color: 'red', fontSize: '11px' }}>
                                {entry.ddsError}
                            </td>
                            <td style={{ padding: '8px', border: '1px solid #ddd' }}>
                                {entry.isValid ? '✅' : '❌'}
                            </td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
};

export default DebugEntries;
