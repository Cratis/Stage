// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { cleanup, render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { RenderBindingScopeProvider } from '@cratis/scene.react';
import { stageComponents } from './stageComponents';
import { element } from './testElements';

const Summary = stageComponents['core:summary'];
const summary = element('history', 'core:summary', { typeName: 'ItemHistory' }, {
    fields: [
        element('name', 'core:field', { property: 'name', label: 'Name' }),
        element('entries', 'core:field', { property: 'entries', label: 'History' }),
    ],
});

function show(entries: unknown[]) {
    render(
        <RenderBindingScopeProvider queryResults={{ ItemHistory: [{ name: 'Rope', entries }] }}>
            <Summary element={summary} slots={{}} />
        </RenderBindingScopeProvider>,
    );
}

describe('a summary with a child collection', () => {
    afterEach(cleanup);

    it('shows each entry as a row in the order it is given', () => {
        show([{ borrowedBy: 'Kim', returned: true }, { borrowedBy: 'Ada', returned: false }]);

        const rows = within(screen.getByRole('table', { name: 'History' })).getAllByRole('row').slice(1);
        expect(rows.map(row => within(row).getAllByRole('cell').map(cell => cell.textContent))).toEqual([['Kim', 'Yes'], ['Ada', 'No']]);
        expect(screen.getByText('Rope').tagName).toBe('DD');
    });

    it('shows no text and no table for an empty collection', () => {
        show([]);

        expect(screen.queryByRole('table')).toBeNull();
        expect(screen.getByText('History').nextElementSibling?.textContent).toBe('');
    });
});
