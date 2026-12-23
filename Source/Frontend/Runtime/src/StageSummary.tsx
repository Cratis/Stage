// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { ExternalComponent } from '@cratis/scene.model';
import { useRenderBindingScope } from '@cratis/scene.react';
import { humanize } from './humanize';
import { readableValue } from './readableValue';

function isRecord(value: unknown): value is Record<string, unknown> {
    return value !== null && typeof value === 'object' && !Array.isArray(value);
}

function textProperty(element: ExternalComponent, name: string, fallback = ''): string {
    const value = element.properties[name];
    return typeof value === 'string' ? value : fallback;
}

/** A value on one line. A collection that is not one of rows reads as its values; any other object has no text form of its own. */
function lineOf(value: unknown): string {
    if (value === null || value === undefined) return '';
    if (Array.isArray(value)) return readableValue(value) ?? '';
    return typeof value === 'object' ? JSON.stringify(value) : String(value);
}

/** The rows of a child collection, in the order the read model holds them, with a column for each property the rows carry. */
function CollectionRows({ rows, label }: { rows: Record<string, unknown>[]; label: string }) {
    const columns = [...new Set(rows.flatMap(row => Object.keys(row)))];
    return (
        <div className='stage-table'>
            <table aria-label={label}>
                <thead>
                    <tr>{columns.map(column => <th key={column} scope='col'>{humanize(column)}</th>)}</tr>
                </thead>
                <tbody>
                    {rows.map((row, index) => <tr key={index}>{columns.map(column => <td key={column}>{readableValue(row[column]) ?? lineOf(row[column])}</td>)}</tr>)}
                </tbody>
            </table>
        </div>
    );
}

/**
 * Renders a Screenplay summary as Scene does - each field's label and its value in the first row of the read model it shows - with a
 * child collection drawn as rows rather than as text.
 */
export function StageSummary({ element }: { element: ExternalComponent }) {
    const { queryResults } = useRenderBindingScope();
    const rows = queryResults?.[textProperty(element, 'typeName')];
    const first = Array.isArray(rows) ? rows.find(isRecord) : undefined;
    const fields = (element.slots?.fields ?? []) as ExternalComponent[];

    return (
        <dl data-scene-id={element.id}>
            {fields.map(field => {
                const property = textProperty(field, 'property');
                const label = textProperty(field, 'label', property);
                const value = first?.[property];
                return (
                    <div key={field.id}>
                        <dt data-scene-id={field.id}>{label}</dt>
                        {first && <dd>{Array.isArray(value) && value.length > 0 && value.every(isRecord) ? <CollectionRows rows={value} label={label} /> : lineOf(value)}</dd>}
                    </div>
                );
            })}
        </dl>
    );
}
