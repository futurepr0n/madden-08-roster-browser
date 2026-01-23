import React from 'react';
import { useFormContext } from 'react-hook-form';

export function PlayerAttributesEditor() {
    const { register } = useFormContext();

    const renderAttribute = (label, name) => (
        <div key={name} style={{ display: 'flex', flexDirection: 'column', alignItems: 'center' }}>
            <label style={{ fontSize: '0.8rem', color: 'var(--text-muted)', marginBottom: '0.2rem' }}>{label}</label>
            <input type="number" {...register(`attributes.${name}`, { valueAsNumber: true, min: 0, max: 99 })}
                style={{ width: '50px', textAlign: 'center' }} />
        </div>
    );

    const groups = [
        { name: 'Physical', attrs: [['SPD', 'spd'], ['STR', 'str'], ['AGI', 'agi'], ['ACC', 'acc'], ['JMP', 'jmp'], ['STA', 'sta'], ['INJ', 'inj'], ['TGH', 'tgh']] },
        { name: 'Skill', attrs: [['OVR', 'ovr'], ['AWR', 'awr'], ['CTH', 'cth'], ['CAR', 'car'], ['BTK', 'btk'], ['KRET', 'kr']] },
        { name: 'Passing', attrs: [['THP', 'thp'], ['THA', 'tha']] },
        { name: 'Defense', attrs: [['TAK', 'tak'], ['PBK', 'pbk'], ['RBK', 'rbk']] },
        { name: 'Kicking', attrs: [['KPW', 'kpw'], ['KAC', 'kac']] },
    ];

    return (
        <div style={{ padding: '1rem', display: 'flex', flexDirection: 'column', gap: '1.5rem', maxHeight: '600px', overflowY: 'auto' }}>
            {groups.map(g => (
                <div key={g.name}>
                    <h3 style={{ fontSize: '1rem', borderBottom: '1px solid var(--border-color)', paddingBottom: '0.5rem', marginBottom: '1rem' }}>{g.name}</h3>
                    <div style={{ display: 'flex', flexWrap: 'wrap', gap: '1rem' }}>
                        {g.attrs.map(([label, name]) => renderAttribute(label, name))}
                    </div>
                </div>
            ))}
        </div>
    );
}
