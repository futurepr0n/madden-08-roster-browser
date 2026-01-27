import React from 'react';
import { useNavigate } from 'react-router-dom';

export function FileRequiredPrompt() {
    const navigate = useNavigate();

    const handleLoadFile = () => {
        navigate('/');
    };

    const handleGoToExplorer = () => {
        navigate('/explorer');
    };

    return (
        <div style={{
            display: 'flex',
            flexDirection: 'column',
            alignItems: 'center',
            justifyContent: 'center',
            height: '100%',
            padding: '2rem'
        }}>
            <div className="glass-panel" style={{
                maxWidth: '600px',
                width: '100%',
                padding: '3rem',
                textAlign: 'center'
            }}>
                <div style={{
                    fontSize: '4rem',
                    marginBottom: '1rem'
                }}>
                    📄
                </div>

                <h2 style={{
                    fontSize: '1.5rem',
                    fontWeight: 'bold',
                    margin: '0 0 1rem 0',
                    color: 'var(--text-main)'
                }}>
                    File Required
                </h2>

                <p style={{
                    color: 'var(--text-muted)',
                    fontSize: '1rem',
                    lineHeight: '1.6',
                    margin: '0 0 2rem 0'
                }}>
                    This feature requires a Madden 08 roster or franchise file to be loaded. 
                    Please upload a file to continue.
                </p>

                <div style={{
                    display: 'flex',
                    gap: '1rem',
                    justifyContent: 'center',
                    flexWrap: 'wrap'
                }}>
                    <button 
                        className="btn btn-primary"
                        onClick={handleLoadFile}
                        style={{
                            padding: '0.75rem 2rem',
                            fontSize: '1rem',
                            fontWeight: '600'
                        }}
                    >
                        Load File
                    </button>

                    <button 
                        className="btn btn-secondary"
                        onClick={handleGoToExplorer}
                        style={{
                            padding: '0.75rem 2rem',
                            fontSize: '1rem'
                        }}
                    >
                        Go to Table Explorer
                    </button>
                </div>

                <p style={{
                    color: 'var(--text-muted)',
                    fontSize: '0.85rem',
                    marginTop: '2rem',
                    marginBottom: '0'
                }}>
                    Supported file types: .ros, .fra, .db, .net
                </p>
            </div>
        </div>
    );
}
