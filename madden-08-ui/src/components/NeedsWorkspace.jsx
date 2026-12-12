import React from 'react';
import { Link } from 'react-router-dom';

// Shown on editing pages when no workspace is open: all editing happens in a workspace copy.
export function NeedsWorkspace({ what = 'this page' }) {
    return (
        <div className="glass-panel" style={{ maxWidth: 640, margin: '2rem auto', padding: '1.5rem' }}>
            <h3 style={{ marginTop: 0 }}>Open a workspace first</h3>
            <p>All editing happens in a workspace — a full copy of your game data — so your game files are never changed until you choose
                Install to Game. To use {what}, start or open a workspace on the <Link to="/">home page</Link>: from your game, from a mod
                folder, or from a single file.</p>
        </div>
    );
}
