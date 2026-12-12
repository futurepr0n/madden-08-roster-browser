import React from 'react';
import { Link, useLocation } from 'react-router-dom';

const navItems = [
    { path: '/', label: 'Players' },
    { path: '/teams', label: 'Teams' },
    { path: '/stadiums', label: 'Stadiums' },
    { path: '/relocation', label: 'Relocation' },
    { path: '/trades', label: 'Trade Center' },
    { path: '/free-agency', label: 'Free Agency' },
    { path: '/depth-charts', label: 'Depth Charts' },
    { path: '/draft', label: 'Draft Board' },
    { path: '/coaches', label: 'Coaches' },
    { path: '/playbook', label: 'Playbook' },
    { path: '/playbook-manager', label: 'Playbook Mgr' },
    { path: '/terf', label: 'TERF Explorer' },
    { path: '/explorer', label: 'Table Explorer' },
    { path: '/logos', label: 'Art Explorer' },
    { path: '/analysis', label: 'File Analysis' },
    { path: '/debug-entries', label: 'Debug' },
    { path: '/gamepad', label: 'Gamepad' },
    { path: '/workspace-files', label: 'Workspace Files' },
    { path: '/install', label: 'Install to Game' },
    { path: '/packs', label: 'Packs' }
];

export function Navigation({ currentFile, currentWorkspace }) {
    const location = useLocation();

    return (
        <nav style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
            {currentWorkspace && (
                <span style={{
                    padding: '0.25rem 0.625rem',
                    borderRadius: '4px',
                    fontSize: '0.75rem',
                    fontWeight: '600',
                    background: currentWorkspace.source === 'modded'
                        ? 'rgba(168, 85, 247, 0.2)' : 'rgba(59, 130, 246, 0.2)',
                    color: currentWorkspace.source === 'modded' ? '#c084fc' : '#60a5fa',
                    border: `1px solid ${currentWorkspace.source === 'modded'
                        ? 'rgba(168, 85, 247, 0.4)' : 'rgba(59, 130, 246, 0.4)'}`,
                    marginRight: '0.25rem'
                }}>
                    {currentWorkspace.source === 'modded' ? 'Modded' : 'Original'} Session
                </span>
            )}
            {navItems.map(item => {
                const isActive = location.pathname === item.path;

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
                            cursor: 'pointer'
                        }}
                    >
                        {item.label}
                    </Link>
                );
            })}
        </nav>
    );
}
