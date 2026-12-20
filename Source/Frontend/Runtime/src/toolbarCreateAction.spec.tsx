// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { registerStageCommands } from '../../src/host/commandRegistration';
import { stageComponents } from './stageComponents';
import { StageDataProvider } from './stageData';
import { element } from './testElements';
import { RegisteredTable, registerTestQueries, queryResult } from './testing/queries';
import { commandResult } from './testing/commands';
import { render } from './testing/render';

const StageToolbarItem = stageComponents['core:toolbarItem'];

// The host marks commands whose entity identity is allocated by the runtime. Rows on this screen
// happen to carry a related identifier that the person must still supply for a new shipment.
const planShipment = JSON.stringify({
    type: 'object', 'x-creates': true,
    required: ['orderId', 'carrier'],
    properties: {
        orderId: { type: 'string', format: 'uuid', 'x-concept': 'OrderId' },
        carrier: { type: 'string' },
    },
});
const routes = { commands: { PlanShipment: '/api/plan' }, queries: { AllShipments: '/api/shipments' }, commandSchemas: { PlanShipment: planShipment } };
const rows = [{ orderId: '7d1c8f3a-0000-4000-8000-000000000001', consignee: 'Fjordline' }, { orderId: '7d1c8f3a-0000-4000-8000-000000000002', consignee: 'Norsk Fisk', carrier: 'Other' }];
const typedOrder = '9a9a9a9a-0000-4000-8000-000000000009';

async function renderShipments(actionProperties: Record<string, unknown> = {}, plain = false, screenRows = rows, schema = planShipment) {
    const activeRoutes = { ...routes, commandSchemas: { PlanShipment: schema } };
    registerStageCommands(activeRoutes);
    registerTestQueries(routes.queries);
    const fetched = vi.fn((_: RequestInfo | URL, init?: RequestInit) => init?.method === 'POST'
        ? Promise.resolve({ ok: true, json: async () => commandResult() })
        : Promise.resolve({ ok: true, json: async () => queryResult({ data: screenRows }) }));
    vi.stubGlobal('fetch', fetched);
    globalThis.location.hash = '#/Shipments';
    const table = element('shipments', 'core:table', { query: 'AllShipments', typeName: 'ShipmentRow' }, { columns: [element('consignee', 'core:column', { property: 'consignee', label: 'Consignee' })] });
    const isOutlet = Array.isArray(actionProperties.items);
    const item = isOutlet
        ? element('plan', 'core:outletItems', { name: 'plan', kind: 'actions', ...actionProperties })
        : element('plan', plain ? 'core:action' : 'core:toolbarItem', { name: 'plan', kind: 'Action', label: 'Add shipment', target: 'PlanShipment', command: 'PlanShipment', ...actionProperties });
    const Action = isOutlet ? stageComponents['core:outletItems'] : plain ? stageComponents['core:action'] : StageToolbarItem;
    await act(async () => {
        render(<StageDataProvider routes={activeRoutes} locale='en' locales={['en']} screen='Shipments'>
            <Action element={item} slots={{}} />
            <RegisteredTable element={table} slots={{}} />
        </StageDataProvider>);
    });
    if (screenRows.length > 0) await screen.findByText('Fjordline');
    return fetched;
}

async function submit(fetched: Awaited<ReturnType<typeof renderShipments>>) {
    fireEvent.click(screen.getByRole('button', { name: 'Add shipment' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Order Id', { exact: false }), { target: { value: typedOrder } });
    fireEvent.change(within(dialog).getByLabelText('Carrier', { exact: false }), { target: { value: 'Posten' } });
    await act(async () => { fireEvent.click(within(dialog).getByRole('button', { name: 'Add shipment' })); });
    await waitFor(() => expect(fetched.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(true));
    const [, init] = fetched.mock.calls.find(([, request]) => request?.method === 'POST')!;
    return JSON.parse(String(init?.body)) as Record<string, unknown>;
}

describe('a toolbar action that creates an entity beside a list carrying a related identifier', () => {
    afterEach(() => { vi.unstubAllGlobals(); globalThis.localStorage?.clear(); });

    it('opens a route-only plain creation on an empty list despite an advisory row hint', async () => {
        const fetched = await renderShipments({ rowAction: true }, true, []);
        expect((screen.getByRole('button', { name: 'Add shipment' }) as HTMLButtonElement).disabled).toBe(false);
        expect(await submit(fetched)).toEqual({ orderId: typedOrder, carrier: 'Posten' });
    });

    it('does not take an existing row identity for a route-only plain creation', async () => {
        const fetched = await renderShipments({ rowAction: true }, true);
        fireEvent.click(screen.getByText('Norsk Fisk'));
        expect(await submit(fetched)).toEqual({ orderId: typedOrder, carrier: 'Posten' });
    });

    it('does not promote an explicit negative schema through a stale creation hint', async () => {
        await renderShipments({ createsEntity: true, rowAction: true }, true, rows, planShipment.replace('"x-creates":true', '"x-creates":false'));
        await waitFor(() => expect((screen.getByRole('button', { name: 'Add shipment' }) as HTMLButtonElement).disabled).toBe(true));
    });

    it('is enabled without selecting a row', async () => {
        await renderShipments();
        expect((screen.getByRole('button', { name: 'Add shipment' }) as HTMLButtonElement).disabled).toBe(false);
    });

    it('waits for selection when the creation explicitly targets an item', async () => {
        await renderShipments({ actionSubject: 'item', subjectInputs: { orderId: { subject: 'item.orderId' } } });
        expect((screen.getByRole('button', { name: 'Add shipment' }) as HTMLButtonElement).disabled).toBe(true);
    });

    describe('given an item action and a selected shipment', () => {
        it.each([
            { label: 'submits directly when every input is bound', carrierPath: 'item.consignee', asked: false },
            { label: 'asks for an unbound input without guessing from a same-named row property', carrierPath: undefined, asked: true },
        ])('$label', async ({ carrierPath, asked }) => {
            const inputParameters = [
                { name: 'orderId', binding: { kind: 'dataContext', path: 'item.orderId' } },
                ...(carrierPath ? [{ name: 'carrier', binding: { kind: 'dataContext', path: carrierPath } }] : []),
            ];
            const fetched = await renderShipments({ items: [{ kind: 'button', id: 'plan', title: 'Add shipment', command: 'PlanShipment', subject: 'item', parameters: inputParameters }] });
            fireEvent.click(screen.getByText('Norsk Fisk'));

            await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Add shipment' })); });
            if (asked) {
                const dialog = await screen.findByRole('dialog');
                expect(within(dialog).queryByLabelText('Order Id', { exact: false })).toBeNull();
                const carrier = within(dialog).getByLabelText('Carrier', { exact: false });
                expect((carrier as HTMLInputElement).value).toBe('');
                fireEvent.change(carrier, { target: { value: 'Posten' } });
                await act(async () => { fireEvent.click(within(dialog).getByRole('button', { name: 'Add shipment' })); });
            } else {
                expect(screen.queryByRole('dialog')).toBeNull();
            }

            await waitFor(() => expect(fetched.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(true));
            const [, init] = fetched.mock.calls.find(([, request]) => request?.method === 'POST')!;
            expect(JSON.parse(String(init?.body))).toEqual({ orderId: rows[1].orderId, carrier: asked ? 'Posten' : rows[1].consignee });
        });
    });

    it('submits the entered identifier rather than the selected row key', async () => {
        const fetched = await renderShipments();
        fireEvent.click(screen.getByText('Norsk Fisk'));
        expect(await submit(fetched)).toEqual({ orderId: typedOrder, carrier: 'Posten' });
    });
});
