import React from 'react';
import { useFormContext } from 'react-hook-form';

export function PlayerContractEditor() {
    const { register, watch } = useFormContext();
    const salaries = watch('contract.salaries');

    return (
        <div style={{ padding: '1rem' }}>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem', marginBottom: '2rem' }}>
                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Contract Length (Years)</label>
                    <input type="number" {...register('contract.length', { valueAsNumber: true, min: 1, max: 7 })} />
                </div>
                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Years Left</label>
                    <input type="number" {...register('contract.yearsLeft', { valueAsNumber: true, min: 0, max: 7 })} />
                </div>
                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Total Salary</label>
                    <input type="number" {...register('contract.totalSalary', { valueAsNumber: true })} />
                </div>
                <div>
                    <label style={{ display: 'block', marginBottom: '0.5rem', color: 'var(--text-muted)' }}>Total Bonus</label>
                    <input type="number" {...register('contract.totalBonus', { valueAsNumber: true })} />
                </div>
            </div>

            <h3 style={{ fontSize: '1rem', borderBottom: '1px solid var(--border-color)', paddingBottom: '0.5rem', marginBottom: '1rem' }}>Yearly Breakdown</h3>
            <table style={{ width: '100%', textAlign: 'left', fontSize: '0.9rem' }}>
                <thead>
                    <tr>
                        <th style={{ padding: '0.5rem' }}>Year</th>
                        <th style={{ padding: '0.5rem' }}>Salary</th>
                        <th style={{ padding: '0.5rem' }}>Bonus</th>
                        <th style={{ padding: '0.5rem' }}>Total</th>
                    </tr>
                </thead>
                <tbody>
                    {salaries && salaries.map((s, i) => (
                        <tr key={i} style={{ borderBottom: '1px solid var(--glass-border)' }}>
                            <td style={{ padding: '0.5rem' }}>{i + 1}</td>
                            <td style={{ padding: '0.5rem' }}>${(s.salary).toLocaleString()}</td>
                            <td style={{ padding: '0.5rem' }}>${(s.bonus).toLocaleString()}</td>
                            <td style={{ padding: '0.5rem' }}>${(s.salary + s.bonus).toLocaleString()}</td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
}
