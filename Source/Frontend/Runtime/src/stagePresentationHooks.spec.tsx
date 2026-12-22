// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PrimeReactProvider } from '@primereact/core';
import { FormGenerationMode } from '@cratis/scene.model';
import { StageDataProvider } from './stageData';
import { loadStageCustomizations, type StageCustomize } from './stageCustomizations';
import type { StageFieldWrapperProps } from './stagePresentation';
import { ScreenPlacement, ScreenSlice } from './stageStructure';
import { element } from './testElements';
import { RegisteredForm, commandResult } from './testing/commands';
import { RegisteredTable, registerTestQueries, queryResult } from './testing/queries';

const customizeWith = (customize: StageCustomize) => loadStageCustomizations({ '../Customizations/index.tsx': async () => ({ customize }) });

const renderTable = (typeName: string | undefined = 'InvoiceSummary', slotScreen?: string, dialog?: string) => {
    const routes = { commands: {}, queries: { ListInvoices: '/api/invoices' } };
    registerTestQueries(routes.queries);
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve({ ok: true, json: async () => queryResult({ data: [{ number: 'A-1', overdue: true }, { number: 'A-2', overdue: false }] }) })));
    globalThis.location.hash = '#/Invoices';
    const table = element('invoices', 'core:table', { query: 'ListInvoices', ...(typeName ? { typeName } : {}) }, {
        columns: [element('number', 'core:column', { property: 'number', label: 'Number' })],
    });
    render(
        <PrimeReactProvider>
            <StageDataProvider routes={routes} locale='en' locales={['en']} screen='Invoices'>
                {slotScreen ? <ScreenSlice screen={slotScreen}><ScreenPlacement name={dialog ?? slotScreen}><RegisteredTable element={table} slots={{}} /></ScreenPlacement></ScreenSlice> : <RegisteredTable element={table} slots={{}} />}
            </StageDataProvider>
        </PrimeReactProvider>,
    );
};

const rowOf = async (number: string) => (await screen.findByText(number)).closest('tr')!;

const schema = JSON.stringify({ type: 'object', required: ['ownerId'], properties: { ownerId: { type: 'string' }, name: { type: 'string' } } });

const renderForm = () => render(
    <PrimeReactProvider>
        <StageDataProvider routes={{ commands: { AddPet: '/api/pets/add' }, queries: {} }} locale='en' locales={['en']} screen='Pets'>
            <RegisteredForm element={element('add-pet', 'Stage:commandForm', { command: 'AddPet', label: 'Add pet', schema, generationMode: FormGenerationMode.Auto })} />
        </StageDataProvider>
    </PrimeReactProvider>,
);

const Wrapper = ({ command, field, children }: StageFieldWrapperProps) => <div data-testid={`${command}.${field}`}>{children}</div>;

describe('the presentation hooks of the customizations', () => {
    afterEach(async () => { vi.restoreAllMocks(); vi.unstubAllGlobals(); globalThis.localStorage?.clear(); await loadStageCustomizations({}); });

    it('gives each table row the class its provider returns', async () => {
        await customizeWith(stage => stage.rowClass(({ screen: name, readModel, row }) => row.overdue ? `${name}-${readModel}` : undefined));
        renderTable();

        expect((await rowOf('A-1')).className).toBe('Invoices-InvoiceSummary');
        expect((await rowOf('A-2')).hasAttribute('class')).toBe(false);
    });

    it('names the screen of the slot a table is placed in', async () => {
        await customizeWith(stage => stage.rowClass(({ screen: name }) => name));
        renderTable('InvoiceSummary', 'OverdueInvoices');

        expect((await rowOf('A-1')).className).toBe('OverdueInvoices');
    });

    it('names the dialog a table is placed in', async () => {
        await customizeWith(stage => stage.rowClass(({ screen: name }) => name));
        renderTable('InvoiceSummary', 'Invoices', 'OverdueInvoices');

        expect((await rowOf('A-1')).className).toBe('OverdueInvoices');
    });

    it('gives no read model name when the table declares none', async () => {
        await customizeWith(stage => stage.rowClass(({ readModel }) => readModel === undefined ? 'unnamed' : 'named'));
        renderTable('');

        expect((await rowOf('A-1')).className).toBe('unnamed');
    });

    it('keeps the rows when the row class provider fails', async () => {
        vi.spyOn(console, 'error').mockImplementation(() => undefined);
        await customizeWith(stage => stage.rowClass(() => { throw new Error('provider'); }));
        renderTable();

        expect((await rowOf('A-1')).hasAttribute('class')).toBe(false);
    });

    it('keeps the fields when the field wrapper fails', async () => {
        vi.spyOn(console, 'error').mockImplementation(() => undefined);
        await customizeWith(stage => stage.fieldWrapper(() => { throw new Error('wrapper'); }));
        renderForm();

        expect(screen.getByLabelText('Name')).toBeDefined();
        expect(screen.getByLabelText('Owner id')).toBeDefined();
    });

    it('wraps every form field and still submits what the user entered', async () => {
        await customizeWith(stage => stage.fieldWrapper(Wrapper));
        const fetch = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult({ isSuccess: true }) });
        vi.stubGlobal('fetch', fetch);
        renderForm();

        expect(screen.getByTestId('AddPet.name').contains(screen.getByLabelText('Name'))).toBe(true);
        expect(screen.getByTestId('AddPet.ownerId').contains(screen.getByLabelText('Owner id'))).toBe(true);
        fireEvent.change(screen.getByLabelText('Owner id'), { target: { value: 'o-1' } });
        fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Rex' } });
        fireEvent.click(screen.getByRole('button', { name: 'Add pet' }));

        await waitFor(() => expect(fetch.mock.calls.some(([, init]) => typeof init?.body === 'string' && init.body.includes('o-1') && init.body.includes('Rex'))).toBe(true));
    });

    it('drops the hooks when an application without customizations loads', async () => {
        await customizeWith(stage => { stage.rowClass(() => 'custom'); stage.fieldWrapper(Wrapper); });
        await loadStageCustomizations({});
        renderForm();
        renderTable();

        expect(screen.queryByTestId('AddPet.ownerId')).toBeNull();
        expect((await rowOf('A-1')).hasAttribute('class')).toBe(false);
    });
});
