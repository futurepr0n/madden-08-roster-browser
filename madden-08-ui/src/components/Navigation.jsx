import React from 'react';
import { Link, useLocation } from 'react-router-dom';

const navItems = [
    { path: '/', label: 'Players', requiresFile: true },
    { path: '/teams', label: 'Teams', requiresFile: true },
    { path: '/stadiums', label: 'Stadiums', requiresFile: true },
    { path: '/relocation', label: 'Relocation', requiresFile: true },
    { path: '/trades', label: 'Trade Center', requiresFile: true },
    { path: '/free-agency', label: 'Free Agency', requiresFile: true },
    { path: '/depth-charts', label: 'Depth Charts', requiresFile: true },
    { path: '/draft', label: 'Draft Board', requiresFile: true },
    { path: '/coaches', label: 'Coaches', requiresFile: true },
    { path: '/explorer', label: 'Table Explorer', requiresFile: false },
    { path: '/logos', label: 'Logo Explorer', requiresFile: false },
    { path: '/debug-entries', label: 'Debug', requiresFile: false }
];

export function Navigation({ currentFile }) {
    const location = useLocation();

    return (
        <nav style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
            {navItems.map(item => {
                const isActive = location.pathname === item.path;
                const showBadge = item.requiresFile && !currentFile;
                
                return (
                    <Link
                        key={item.path}
                        to={item.path}
                        className={`btn ${isActive ? '' : 'btn-secondary'}`}
                        style={{
                            textDecoration: 'none',
                            padding: '0.5rem 1rem',
                            borderRadius: '6px',
                            fontSize: '0.9rem',
                            display: 'inline-flex',
                            alignItems: 'center',
                            gap: '0.5rem',
                            cursor: 'pointer',
                            opacity: showBadge ? 0.6 : 1
                        }}
                    >
                        {item.label}
                        {showBadge && (
                            <span style={{
                                fontSize: '0.75rem',
                                opacity: 0.7
                            }}>
                                📄
                            </span>
                        )}
                    </Link>
                );
            })}
        </nav>
    );
}
