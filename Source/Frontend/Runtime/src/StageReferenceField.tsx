// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useId, useState, type ReactNode } from 'react';
import { asCommandFormField, type WrappedFieldProps } from '@cratis/arc.react/commands';
import { useStageData, useStageQuery } from './stageData';
import type { SchemaProperty, SchemaReference } from './stageFormSchema';

interface ReferenceInputProps extends WrappedFieldProps<unknown> {
    id?: string;
    reference: SchemaReference;
    title: string;
    disabled?: boolean;
}

/** A row a person can choose: its key as the query returned it (a string or a number), the option value that key shows as, and its label. */
interface Choice { key: string | number; value: string; label: string; }

function ReferenceInput(props: ReferenceInputProps) {
    const scope = useId();
    const { routes, routesReady } = useStageData();
    const route = routes?.queries?.[props.reference.query];
    const ready = routesReady && !!route;
    const result = useStageQuery({ scope, name: props.reference.query, route, ready, publish: false });
    const selected = typeof props.value === 'string' || typeof props.value === 'number' ? props.value : '';
    if (!ready || result.error) return <>
        <input id={props.id} aria-label={props.title} aria-invalid={props.invalid} value={String(selected)} onChange={event => props.onChange(event.target.value)} onBlur={props.onBlur} required={props.required} disabled={props.disabled} />
        {result.error && <span role='alert'>{result.error}</span>}
    </>;

    return <FilterableChoices {...props} selected={selected} choices={choicesOf(result.rows, props.reference)} loading={result.loading} />;
}

function optionId(key: string | number): string {
    return key === '' ? '' : `${typeof key}:${key}`;
}

/** One choice per typed key: a repeated row keeps the first row's label, so every option is unambiguous. */
function choicesOf(rows: Record<string, unknown>[], reference: SchemaReference): Choice[] {
    const choices = new Map<string, Choice>();
    for (const row of rows) {
        const key = row[reference.value];
        if (typeof key !== 'string' && typeof key !== 'number') continue;
        const value = optionId(key);
        if (!choices.has(value)) choices.set(value, { key, value, label: String(row[reference.label] ?? key) });
    }
    return [...choices.values()];
}

function FilterableChoices({ id, onChange, onBlur, invalid, title, required, disabled, selected, choices, loading }: ReferenceInputProps & { selected: string | number; choices: Choice[]; loading: boolean }) {
    const [filter, setFilter] = useState('');
    const selectedId = optionId(selected);
    const visible = choices.filter(choice => choice.value === selectedId || choice.label.toLocaleLowerCase().includes(filter.toLocaleLowerCase()));
    const missing = selectedId !== '' && !choices.some(choice => choice.value === selectedId);
    // A chosen row submits its key as the query returned it, so a numeric key stays a number.
    const choose = (value: string) => onChange(choices.find(choice => choice.value === value)?.key ?? (value === selectedId ? selected : ''));
    return <div className='stage-reference-field'>
        <input type='search' aria-label={`Filter ${title}`} value={filter} onChange={event => setFilter(event.target.value)} disabled={disabled || loading} />
        <select id={id} aria-label={title} aria-invalid={invalid} value={selectedId} onChange={event => choose(event.target.value)} onBlur={onBlur} required={required} disabled={disabled || loading}>
            <option value=''>Choose {title}</option>
            {missing && <option value={selectedId}>{selected}</option>}
            {visible.map(choice => <option key={choice.value} value={choice.value}>{choice.label}</option>)}
        </select>
        <ChoiceStatus loading={loading} empty={choices.length === 0} />
    </div>;
}

function ChoiceStatus({ loading, empty }: { loading: boolean; empty: boolean }) {
    if (loading) return <span role='status'>Loading choices…</span>;
    return empty ? <span>No choices available</span> : null;
}

/** Leaves ordinary fields unchanged; replaces only a field with a modeled reference. */
export function withReferenceField(descriptor: SchemaProperty | undefined, props: { value: (command: unknown) => unknown; fieldName: string; title: string; required: boolean }, fallback: ReactNode): ReactNode {
    return descriptor?.reference ? <StageReferenceField {...props} reference={descriptor.reference} /> : fallback;
}

/** A reference picker bound to Arc's native command field value and validation. */
export const StageReferenceField = asCommandFormField<ReferenceInputProps>(ReferenceInput, { defaultValue: '' });
