// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PrimeReactProvider } from '@primereact/core';
import { StageDataProvider } from './stageData';
import { element } from './testElements';
import { RegisteredTable, registerTestQueries, queryResult } from './testing/queries';

const rows = [
    { number: 'A-1', dueState: 'Overdue', dueStateTone: 'danger' },
    { number: 'A-2', dueState: null, dueStateTone: null },
];

describe('a table whose query carries tones', () => {
    afterEach(() => { vi.unstubAllGlobals(); });

    it('marks a toned row and shows its words, and leaves an untoned row bare', async () => {
        const routes = { commands: {}, queries: { ListOpenInvoices: '/api/invoices' } };
        registerTestQueries(routes.queries);
        vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: true, json: async () => queryResult({ data: rows }) })));
        globalThis.location.hash = '#/Invoices';
        const table = element('invoices', 'core:table', { query: 'ListOpenInvoices', typeName: 'InvoiceSummary', toneField: 'dueStateTone' }, {
            columns: [
                element('number', 'core:column', { property: 'number', label: 'Number' }),
                element('due', 'core:column', { property: 'dueState', label: 'Due', kind: 'status', tones: { Overdue: 'danger' } }),
            ],
        });
        render(
            <PrimeReactProvider>
                <StageDataProvider routes={routes} locale='en' locales={['en']} screen='Invoices'>
                    <RegisteredTable element={table} slots={{}} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        const danger = (await screen.findByText('A-1')).closest('tr')!;
        const none = screen.getByText('A-2').closest('tr')!;
        expect(danger.getAttribute('data-tone')).toBe('danger');
        expect(danger.textContent).toContain('Overdue');
        expect(none.hasAttribute('data-tone')).toBe(false);
        expect(none.querySelector('.stage-status')).toBeNull();
    });
});
