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
    { path: '/explorer', label: 'Table Explorer' },
    { path: '/logos', label: 'Logo Explorer' }
];

export function Navigation() {
    const location = useLocation();

    return (
        <nav style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
            {navItems.map(item => (
                <Link
                    key={item.path}
                    to={item.path}
                    className={`btn ${location.pathname === item.path ? '' : 'btn-secondary'}`}
                    style={{
                        textDecoration: 'none',
                        padding: '0.5rem 1rem',
                        borderRadius: '6px',
                        fontSize: '0.9rem',
                        display: 'inline-block',
                        cursor: 'pointer'
                    }}
                >
                    {item.label}
                </Link>
            ))}
        </nav>
    );
}
