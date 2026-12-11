import React, { useState, useEffect } from 'react';
import { useForm, FormProvider } from 'react-hook-form';

import { coachesApi, teamsApi } from '../api';

// Playbook dropdown options (in-game names from the server). A current value that isn't in the list is kept
// as "Unknown playbook N" so saving never silently changes it.
function playbookOptions(map, current) {
    const entries = Object.entries(map || {});
    if (current !== undefined && current !== null && !entries.some(([, v]) => v === current))
        entries.unshift([`Unknown playbook ${current}`, current]);
    return entries;
}

export function CoachEditorModal({ coach, onClose, onUpdate }) {
    const methods = useForm({ defaultValues: coach });
    const [isSaving, setIsSaving] = useState(false);
    const [teams, setTeams] = useState([]);
    const [metadata, setMetadata] = useState(null);

    const isCoachDataComplete = coach && coach.name && coach.position !== undefined && coach.age !== undefined;

    useEffect(() => {
        const fetchData = async () => {
            try {
                const [teamsRes, metaRes] = await Promise.all([
                    teamsApi.getAll(),
                    coachesApi.getMetadata()
                ]);
                setTeams(teamsRes.data);
                setMetadata(metaRes.data);
            } catch (err) {
                console.error('Failed to load data:', err);
            }
        };

        if (isCoachDataComplete) {
            fetchData();
        }
    }, [isCoachDataComplete]);
    const [activeTab, setActiveTab] = useState('bio');

    const onSubmit = async (data) => {
        setIsSaving(true);
        try {
            await coachesApi.update(data);
            onUpdate();
            onClose();
        } catch (err) {
            alert('Failed to save: ' + err.message);
        } finally {
            setIsSaving(false);
        }
    };

    const SliderInput = ({ label, registerName, min = 0, max = 99 }) => (
        <div style={{ marginBottom: '1rem' }}>
            <label style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>
                <span>{label}</span>
                <span>{methods.watch(registerName)}</span>
            </label>
            <input
                type="range"
                min={min}
                max={max}
                {...methods.register(registerName, { valueAsNumber: true })}
                style={{ width: '100%', cursor: 'pointer' }}
            />
        </div>
    );

    if (!metadata) {
        return (
            <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.5)', display: 'flex', alignItems: 'center', justifyContent: 'center', backdropFilter: 'blur(5px)' }}>
                <div className="glass-panel" style={{ width: '900px', height: '85vh', display: 'flex', flexDirection: 'column' }}>
                    <h2 style={{ margin: 0 }}>Edit Coach: {coach.name}</h2>
                    <p style={{ color: 'var(--text-muted)' }}>Loading coach data...</p>
                </div>
            </div>
        );
    }

    return (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.5)', display: 'flex', alignItems: 'center', justifyContent: 'center', backdropFilter: 'blur(5px)' }}>
            <div className="glass-panel" style={{ width: '900px', height: '85vh', display: 'flex', flexDirection: 'column' }}>
                <div style={{ padding: '1.5rem', borderBottom: '1px solid var(--border-color)', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <h2 style={{ margin: 0 }}>Edit Coach: {coach.name}</h2>
                    <div style={{ display: 'flex', gap: '0.5rem' }}>
                        <button className={`btn ${activeTab === 'bio' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('bio')}>Bio & Contract</button>
                        <button className={`btn ${activeTab === 'strategy' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('strategy')}>Strategy</button>
                        <button className={`btn ${activeTab === 'attributes' ? '' : 'btn-secondary'}`} onClick={() => setActiveTab('attributes')}>Attributes</button>
                    </div>
                </div>

                <div style={{ flex: 1, overflowY: 'auto', padding: '1.5rem' }}>
                    <FormProvider {...methods}>
                        <form id="coach-form" onSubmit={methods.handleSubmit(onSubmit)}>
                            {activeTab === 'bio' && (
                                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem' }}>
                                    <div>
                                        <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Name</label>
                                        <input {...methods.register('name')} />
                                    </div>
                                    <div>
                                        <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Age</label>
                                        <input type="number" {...methods.register('age', { valueAsNumber: true })} />
                                    </div>
                                    <div>
                                        <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Position</label>
                                        <select {...methods.register('position', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                                            {Object.entries(metadata.CoachPositions || {}).map(([label, value]) => (
                                                <option key={value} value={value}>{label}</option>
                                            ))}
                                        </select>
                                    </div>
                                    <div>
                                        <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Team</label>
                                        <select {...methods.register('teamId', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                                            <option value={0}>Free Agent</option>
                                            {teams.map(t => (
                                                <option key={t.id} value={t.id}>{t.nickName || t.name}</option>
                                            ))}
                                        </select>
                                    </div>
                                    <div>
                                        <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Salary</label>
                                        <input type="number" {...methods.register('salary', { valueAsNumber: true })} />
                                    </div>
                                    <div>
                                        <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Years Left</label>
                                        <input type="number" {...methods.register('contractYearsLeft', { valueAsNumber: true })} />
                                    </div>
                                    <div style={{ gridColumn: 'span 2' }}>
                                        <SliderInput label="Approval Rating" registerName="approvalRating" min={1} max={99} />
                                    </div>
                                </div>
                            )}

                            {activeTab === 'strategy' && (
                                <div>
                                    <h3 style={{ marginBottom: '1rem' }}>Offensive Strategy</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem', marginBottom: '2rem' }}>
                                        <div>
                                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Offensive Playbook</label>
                                            <select {...methods.register('strategy.offensePlaybook', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                                                {playbookOptions(metadata.OffensivePlaybooks, coach?.strategy?.offensePlaybook).map(([label, value]) => (
                                                    <option key={value} value={value}>{label}</option>
                                                ))}
                                            </select>
                                        </div>
                                        <div>
                                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Defense Base Formation</label>
                                            <select {...methods.register('strategy.defenseBaseFormation', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                                                {Object.entries(metadata.DefenseBaseFormations || {}).map(([label, value]) => (
                                                    <option key={value} value={value}>{label}</option>
                                                ))}
                                            </select>
                                        </div>
                                        <SliderInput label="Offense Aggression" registerName="strategy.offenseAggression" min={21} max={79} />
                                        <SliderInput label="Offense Pass %" registerName="strategy.offensePassPercent" min={21} max={79} />
                                        <div style={{ gridColumn: 'span 2' }}>
                                            <SliderInput label="RB Load %" registerName="strategy.runningBackLoadPercent" min={50} max={90} />
                                        </div>
                                    </div>

                                    <h3 style={{ marginBottom: '1rem' }}>Defensive Strategy</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem', marginBottom: '2rem' }}>
                                        <div>
                                            <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Defensive Playbook</label>
                                            <select {...methods.register('strategy.defensePlaybook', { valueAsNumber: true })} style={{ width: '100%', padding: '0.5rem', background: 'rgba(0,0,0,0.2)', border: '1px solid var(--border-color)', color: 'var(--text-main)', borderRadius: '6px' }}>
                                                {playbookOptions(metadata.DefensivePlaybooks, coach?.strategy?.defensePlaybook).map(([label, value]) => (
                                                    <option key={value} value={value}>{label}</option>
                                                ))}
                                            </select>
                                        </div>
                                        <SliderInput label="Defense Aggression" registerName="strategy.defenseAggression" min={21} max={79} />
                                        <SliderInput label="Defense Pass %" registerName="strategy.defensePassPercent" min={21} max={79} />
                                    </div>
                                </div>
                            )}

                            {activeTab === 'attributes' && (
                                <div>
                                    <h3 style={{ marginBottom: '1rem' }}>Core Skills</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem', marginBottom: '2rem' }}>
                                        <SliderInput label="Motivation" registerName="attributes.motivation" min={0} max={99} />
                                        <SliderInput label="Work Ethic" registerName="attributes.workEthic" min={0} max={99} />
                                        <SliderInput label="Chemistry" registerName="attributes.chemistry" min={0} max={99} />
                                        <SliderInput label="Knowledge" registerName="attributes.knowledge" min={0} max={99} />
                                    </div>

                                    <h3 style={{ marginBottom: '1rem' }}>Unit Skills</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem', marginBottom: '2rem' }}>
                                        <SliderInput label="Offense" registerName="attributes.offense" min={0} max={99} />
                                        <SliderInput label="Defense" registerName="attributes.defense" min={0} max={99} />
                                    </div>

                                    <h3 style={{ marginBottom: '1rem' }}>Positional Skills</h3>
                                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem' }}>
                                        <SliderInput label="Quarterbacks" registerName="attributes.quarterbacks" min={0} max={99} />
                                        <SliderInput label="Running Backs" registerName="attributes.runningBacks" min={0} max={99} />
                                        <SliderInput label="Wide Receivers" registerName="attributes.wideReceivers" min={0} max={99} />
                                        <SliderInput label="Offensive Line" registerName="attributes.offensiveLine" min={0} max={99} />
                                        <SliderInput label="Defensive Line" registerName="attributes.defensiveLine" min={0} max={99} />
                                        <SliderInput label="Linebackers" registerName="attributes.lineBackers" min={0} max={99} />
                                        <SliderInput label="Defensive Backs" registerName="attributes.defensiveBacks" min={0} max={99} />
                                        <SliderInput label="Safeties" registerName="attributes.safeties" min={0} max={99} />
                                        <SliderInput label="Kickers" registerName="attributes.kickers" min={0} max={99} />
                                        <SliderInput label="Punters" registerName="attributes.punters" min={0} max={99} />
                                    </div>
                                </div>
                            )}
                        </form>
                    </FormProvider>
                </div>

                <div style={{ padding: '1.5rem', borderTop: '1px solid var(--border-color)', display: 'flex', justifyContent: 'flex-end', gap: '1rem' }}>
                    <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
                    <button type="submit" form="coach-form" className="btn" disabled={isSaving}>{isSaving ? 'Saving...' : 'Save Changes'}</button>
                </div>
            </div>
        </div>
    );
}
