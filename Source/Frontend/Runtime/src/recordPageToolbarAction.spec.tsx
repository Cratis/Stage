// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PrimeReactProvider } from '@primereact/core';
import { registerStageCommands } from '../../src/host/commandRegistration';
import { stageComponents } from './stageComponents';
import { StageDataProvider } from './stageData';
import { StageQueryBindings } from './stageQueryBindings';
import { StageScreenTables } from './stageScreenTables';
import { element } from './testElements';
import { registerTestQueries, queryResult } from './testing/queries';
import { commandResult } from './testing/commands';

const StageOutletItems = stageComponents['core:outletItems'];
const StageSliceDialog = stageComponents['core:sliceDialog'];
const customerId = '5c1e8a10-0000-4000-8000-000000000042';
const routes = {
    commands: { RenameCustomer: '/api/rename' },
    queries: { CustomerById: '/api/customer' },
    commandSchemas: {
        RenameCustomer: JSON.stringify({
            type: 'object', required: ['customerId', 'name'], properties: {
                customerId: { type: 'string', format: 'uuid', 'x-concept': 'CustomerId', 'x-identity': true },
                name: { type: 'string' },
            },
        }),
    },
};

// A record page as Screenplay compiles it: the toolbar sits in the header, the record is read by the page's `by id` key in the summary.
const toolbar = element('CustomerPage.header.0-toolbar', 'core:outletItems', {
    name: 'actions',
    kind: 'actions',
    items: [{ kind: 'button', id: 'rename', title: 'Rename customer', slice: 'Customers.RenameCustomer' }],
});
const record = element('CustomerPage.summary.0-data', 'core:data', { query: 'CustomerById', by: 'customerId', isCollection: false, typeName: 'CustomerRow' });
const page = element('CustomerPage', 'core:stack', {}, { header: [toolbar], summary: [record] });

const renameButton = () => screen.getAllByRole('button', { name: 'Rename customer' })[0] as HTMLButtonElement;

function renderRecordPage() {
    registerStageCommands(routes);
    registerTestQueries(routes.queries);
    const fetched = vi.fn((_: RequestInfo | URL, init?: RequestInit) => init?.method === 'POST'
        ? Promise.resolve({ ok: true, json: async () => commandResult() })
        : Promise.resolve({ ok: true, json: async () => queryResult({ data: [{ id: customerId, name: 'Fjordline' }] }) }));
    vi.stubGlobal('fetch', fetched);
    render(
        <PrimeReactProvider>
            <StageDataProvider routes={routes} locale='en' locales={['en']} screen='CustomerPage' parameters={{ customerId }}>
                <StageScreenTables element={page}>
                    <StageQueryBindings element={page} />
                    <StageOutletItems element={toolbar} slots={{}} />
                    <StageSliceDialog element={element('dialog', 'core:sliceDialog', { slice: 'Customers.RenameCustomer', command: 'RenameCustomer', title: 'Rename customer' })} slots={{}} />
                </StageScreenTables>
            </StageDataProvider>
        </PrimeReactProvider>,
    );
    return fetched;
}

describe('a toolbar action on a record page', () => {
    afterEach(() => { cleanup(); vi.unstubAllGlobals(); globalThis.localStorage?.clear(); });

    it('is offered for the shown record, and its dialog does not ask for the record\'s key but submits it', async () => {
        const fetched = renderRecordPage();

        await waitFor(() => expect(document.querySelector('section.scene-slice-dialog')).not.toBeNull());
        expect(renameButton().disabled).toBe(false);
        const dialog = document.querySelector('section.scene-slice-dialog') as HTMLElement;
        fireEvent.change(await within(dialog).findByLabelText('Name', { exact: false }), { target: { value: 'Norsk Fisk' } });
        expect(within(dialog).queryByLabelText('Customer Id', { exact: false })).toBeNull();
        await act(async () => { fireEvent.click(within(dialog).getByRole('button', { name: 'Rename customer' })); });

        await waitFor(() => expect(fetched.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(true));
        const [, init] = fetched.mock.calls.find(([, request]) => request?.method === 'POST')!;
        expect(JSON.parse(String(init?.body))).toEqual({ customerId, name: 'Norsk Fisk' });
    });
});
