import React, { useState } from 'react';
import { useForm, FormProvider } from 'react-hook-form';
import { playersApi } from '../api';
import { PlayerBioEditor } from './PlayerBioEditor';
import { PlayerAttributesEditor } from './PlayerAttributesEditor';
import { PlayerContractEditor } from './PlayerContractEditor';

export function PlayerEditor({ player, onClose, onUpdate }) {
    const methods = useForm({ defaultValues: player });
    const [activeTab, setActiveTab] = useState('bio');
    const [saving, setSaving] = useState(false);

    const onSubmit = async (data) => {
        setSaving(true);
        try {
            await playersApi.update(data);
            onUpdate();
            onClose();
        } catch (err) {
            alert("Failed to save: " + err.message);
        } finally {
            setSaving(false);
        }
    };

    const handleBackdropClick = (e) => {
        if (e.target === e.currentTarget) {
            onClose();
        }
    };

    return (
        <div
            style={{
                position: 'fixed',
                inset: 0,
                background: 'rgba(0,0,0,0.5)',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                backdropFilter: 'blur(5px)',
                zIndex: 2000
            }}
            onClick={handleBackdropClick}
        >
            <div className="glass-panel" style={{ width: '800px', height: '80vh', display: 'flex', flexDirection: 'column' }}>
                <div style={{ padding: '1.5rem', borderBottom: '1px solid var(--border-color)', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <h2 style={{ margin: 0 }}>Edit {player.firstName} {player.lastName}</h2>
                    <div style={{ display: 'flex', gap: '0.5rem' }}>
                        <button className={`btn ${activeTab === 'bio' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('bio')}>Bio</button>
                        <button className={`btn ${activeTab === 'attrs' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('attrs')}>Attributes</button>
                        <button className={`btn ${activeTab === 'contract' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('contract')}>Contract</button>
                    </div>
                </div>

                <div style={{ flex: 1, overflowY: 'auto' }}>
                    <FormProvider {...methods}>
                        <form id="player-form" onSubmit={methods.handleSubmit(onSubmit)}>
                            {activeTab === 'bio' && <PlayerBioEditor />}
                            {activeTab === 'attrs' && <PlayerAttributesEditor />}
                            {activeTab === 'contract' && <PlayerContractEditor />}
                        </form>
                    </FormProvider>
                </div>

                <div style={{ padding: '1.5rem', borderTop: '1px solid var(--border-color)', display: 'flex', justifyContent: 'flex-end', gap: '1rem' }}>
                    <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
                    <button type="submit" form="player-form" className="btn" disabled={saving}>{saving ? 'Saving...' : 'Save Changes'}</button>
                </div>
            </div>
        </div>
    );
}
