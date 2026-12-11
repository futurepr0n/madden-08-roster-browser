import React, { useState, useEffect } from 'react';
import { useForm, FormProvider } from 'react-hook-form';
import { playersApi, portraitApi } from '../api';
import { PlayerBioEditor } from './PlayerBioEditor';
import { PlayerAttributesEditor } from './PlayerAttributesEditor';
import { PlayerContractEditor } from './PlayerContractEditor';
import { getRoleName, getRoleColor, ROLE_NONE } from '../utils/roleNames';

export function PlayerEditor({ player, onClose, onUpdate, portraitsLoaded: portraitsLoadedProp }) {
    const methods = useForm({ defaultValues: player });
    const [activeTab, setActiveTab] = useState('bio');
    const [saving, setSaving] = useState(false);
    const [portraitError, setPortraitError] = useState(false);
    const [portraitsLoaded, setPortraitsLoaded] = useState(false);

    // Always verify with backend — prop is a hint, not ground truth
    useEffect(() => {
        portraitApi.getStatus().then(s => setPortraitsLoaded(s.loaded)).catch(() => {});
    }, []);

    // Re-check when parent signals portraits became available
    useEffect(() => {
        if (portraitsLoadedProp) {
            portraitApi.getStatus().then(s => setPortraitsLoaded(s.loaded)).catch(() => {});
        }
    }, [portraitsLoadedProp]);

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

    const primaryRoleColor = getRoleColor(player.primaryRole);
    const secondaryRoleColor = getRoleColor(player.secondaryRole);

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
                    <div style={{ display: 'flex', alignItems: 'center', gap: '1rem' }}>
                        {portraitsLoaded && !portraitError && player.portraitId ? (
                            <img
                                src={portraitApi.getUrl(player.portraitId)}
                                alt=""
                                width={64}
                                height={64}
                                style={{ borderRadius: '50%', objectFit: 'cover', background: 'rgba(255,255,255,0.08)' }}
                                onError={() => setPortraitError(true)}
                            />
                        ) : null}
                        <div>
                            <h2 style={{ margin: 0 }}>Edit {player.firstName} {player.lastName}</h2>
                            <div style={{ display: 'flex', gap: '0.5rem', marginTop: '0.375rem', flexWrap: 'wrap' }}>
                                {player.primaryRole !== undefined && player.primaryRole !== ROLE_NONE && primaryRoleColor && (
                                    <span style={{
                                        padding: '0.125rem 0.5rem', borderRadius: '4px',
                                        fontSize: '0.75rem', fontWeight: '500',
                                        background: primaryRoleColor.bg, color: primaryRoleColor.text,
                                        border: `1px solid ${primaryRoleColor.border}`
                                    }}>
                                        {getRoleName(player.primaryRole)}
                                    </span>
                                )}
                                {player.secondaryRole !== undefined && player.secondaryRole !== ROLE_NONE && secondaryRoleColor && (
                                    <span style={{
                                        padding: '0.125rem 0.5rem', borderRadius: '4px',
                                        fontSize: '0.75rem', fontWeight: '500',
                                        background: secondaryRoleColor.bg, color: secondaryRoleColor.text,
                                        border: `1px solid ${secondaryRoleColor.border}`
                                    }}>
                                        {getRoleName(player.secondaryRole)}
                                    </span>
                                )}
                            </div>
                        </div>
                    </div>
                    <div style={{ display: 'flex', gap: '0.5rem' }}>
                        <button className={`btn ${activeTab === 'bio' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('bio')}>Bio</button>
                        <button className={`btn ${activeTab === 'attrs' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('attrs')}>Attributes</button>
                        <button className={`btn ${activeTab === 'contract' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('contract')}>Contract</button>
                    </div>
                </div>

                <div style={{ flex: 1, overflowY: 'auto' }}>
                    <FormProvider {...methods}>
                        <form id="player-form" onSubmit={methods.handleSubmit(onSubmit)}>
                            {activeTab === 'bio' && <PlayerBioEditor portraitId={player.portraitId} portraitsLoaded={portraitsLoaded} />}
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
