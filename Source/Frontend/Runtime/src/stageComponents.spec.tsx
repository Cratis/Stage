// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { registerTestQueries } from './testing/queries';
import { queryResult } from './testing/queries';
import { fireEvent, render as renderWithoutProvider, screen, waitFor, within } from '@testing-library/react';
import { useEffect, useState } from 'react';
import type { ReactElement } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { ExternalComponent } from '@cratis/scene.model';
import { FormGenerationMode, FormWidthUnit } from '@cratis/scene.model';
import { PrimeReactProvider } from '@primereact/core';
import { StageTable, stageComponents } from './stageComponents';
import { RegisteredAction as StageAction, RegisteredForm as StageCommandForm, registerTestCommand } from './testing/commands';
import { dataChanged, StageDataProvider, useStageData, useStageQuery } from './stageData';
import { element } from './testElements';

// PrimeReact 11's components read their configuration from a `PrimeReactProvider` up the tree - without
// one they throw rather than render unstyled, so every spec needs one even though none of them assert
// anything about theming.
function render(ui: ReactElement) {
    registerTestQueries({ AllInvoices: '/api/sales/invoices/all-invoices' });
    return renderWithoutProvider(<PrimeReactProvider>{ui}</PrimeReactProvider>);
}

function renderWithData(ui: ReactElement) {
    registerTestQueries({ AllInvoices: '/api/sales/invoices/all-invoices' });
    return renderWithoutProvider(
        <PrimeReactProvider>
            <StageDataProvider routes={undefined} locale='en' locales={['en']} screen='Invoices'>{ui}</StageDataProvider>
        </PrimeReactProvider>,
    );
}

function BindingProbe({ path, label = 'selection' }: { path: string | Record<string, unknown>; label?: string }) {
    const value = useStageData().resolveBinding(path as never);
    return <output aria-label={label}>{value === undefined ? '' : String(value)}</output>;
}

function ComponentOutput({ componentId, path, value }: { componentId: string; path: string; value: unknown }) {
    const { setComponentOutput } = useStageData();
    useEffect(() => { setComponentOutput(componentId, path, value); }, [componentId, path, setComponentOutput, value]);
    return null;
}

function commandResult(overrides: Partial<Record<string, unknown>> = {}) {
    return {
        correlationId: '00000000-0000-0000-0000-000000000000',
        isSuccess: true,
        isAuthorized: true,
        isValid: true,
        hasExceptions: false,
        validationResults: [],
        exceptionMessages: [],
        exceptionStackTrace: '',
        authorizationFailureReason: '',
        response: null,
        ...overrides,
    };
}

describe('a synthesized table', () => {
    beforeEach(() => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => (queryResult({ data: [{ invoiceNumber: 'INV-1', amount: 42 }] })),
        }));
    });

    it('reads the modeled query and shows its rows', async () => {
        const table = element('table', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice' }, {
            columns: [
                element('c1', 'core:column', { property: 'invoiceNumber', label: 'Invoice #' }),
                element('c2', 'core:column', { property: 'amount', label: 'Amount' }),
            ],
        });

        render(<StageTable element={table} slots={{}} />);

        expect(await screen.findByText('INV-1')).toBeDefined();
        expect(screen.getByText('42')).toBeDefined();
        expect(fetch).toHaveBeenCalledWith(new URL('http://localhost:3000/api/sales/invoices/all-invoices'), expect.anything());
    });

    it('shows humanized enumeration members for numeric indices and names, while preserving unknown values', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => queryResult({ data: [{ invoiceNumber: 'INV-1', stage: 1 }, { invoiceNumber: 'INV-2', stage: 'newLead' }, { invoiceNumber: 'INV-3', stage: 'unknown' }, { invoiceNumber: 'INV-4', stage: 42 }, { invoiceNumber: 'INV-5', stage: null }] }),
        }));
        const table = element('table', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice' }, {
            columns: [
                element('number', 'core:column', { property: 'invoiceNumber', label: 'Invoice #' }),
                element('stage', 'core:column', { property: 'stage', label: 'Stage', options: ['newLead', 'inProgress', 'won'] }),
            ],
        });

        render(<StageTable element={table} slots={{}} />);

        expect(await screen.findByText('In progress')).toBeDefined();
        expect(screen.getByText('New lead')).toBeDefined();
        expect(screen.getByText('unknown')).toBeDefined();
        expect(screen.getByText('42')).toBeDefined();
        expect(screen.getByText('INV-5')).toBeDefined();
    });

    it('resolves numeric enumeration values by their explicit numbers rather than by position', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => queryResult({ data: [
                { id: 'a', explicit: 1, sparse: 5, negative: -1, named: 'issued', missing: 0 },
                { id: 'b', explicit: 2, sparse: 1, negative: 4, named: 'draft', missing: 7 },
            ] }),
        }));
        const table = element('table', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice' }, {
            columns: [
                element('id', 'core:column', { property: 'id', label: 'Id' }),
                element('explicit', 'core:column', { property: 'explicit', label: 'Explicit', options: ['draft', 'issued'], optionValues: [1, 2] }),
                element('sparse', 'core:column', { property: 'sparse', label: 'Sparse', options: ['low', 'high'], optionValues: [1, 5] }),
                element('negative', 'core:column', { property: 'negative', label: 'Negative', options: ['reversed', 'sent'], optionValues: [-1, 4] }),
                element('named', 'core:column', { property: 'named', label: 'Named', options: ['draft', 'issued'], optionValues: [1, 2] }),
                element('missing', 'core:column', { property: 'missing', label: 'Missing', options: ['draft', 'issued'], optionValues: [1, 2] }),
            ],
        });

        render(<StageTable element={table} slots={{}} />);

        await screen.findByText('Reversed');
        const rows = screen.getAllByRole('row').slice(1).map(row => Array.from(row.querySelectorAll('td')).map(cell => cell.textContent));
        expect(rows).toEqual([
            ['a', 'Draft', 'High', 'Reversed', 'Issued', '0'],
            ['b', 'Issued', 'Low', 'Sent', 'Draft', '7'],
        ]);
    });

    it('resolves same-named queries omitted from the host name map by their distinct attached routes', async () => {
        vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => Promise.resolve({
            ok: true,
            json: async () => queryResult({ data: [{ name: String(input).endsWith('/sales/all') ? 'Sales row' : 'Purchasing row' }] }),
        })));
        const sales = element('sales', 'core:table', { query: 'All', route: '/api/sales/all' });
        const purchasing = element('purchasing', 'core:table', { query: 'All', route: '/api/purchasing/all' });

        render(<><StageTable element={sales} slots={{}} /><StageTable element={purchasing} slots={{}} /></>);

        expect(await screen.findByText('Sales row')).toBeDefined();
        expect(await screen.findByText('Purchasing row')).toBeDefined();
        expect(fetch).toHaveBeenCalledWith(new URL('http://localhost:3000/api/sales/all'), expect.anything());
        expect(fetch).toHaveBeenCalledWith(new URL('http://localhost:3000/api/purchasing/all'), expect.anything());
    });

    it('shows the columns the rows carry when the model declares none', async () => {
        const table = element('table', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice' });
        render(<StageTable element={table} slots={{}} />);

        expect(await screen.findByText('invoiceNumber')).toBeDefined();
        expect(screen.getByText('INV-1')).toBeDefined();
    });

    it('says so when the model exposes no query', () => {
        const table = element('table', 'core:table', { typeName: 'Invoice' }) as ExternalComponent;
        render(<StageTable element={table} slots={{}} />);
        expect(screen.getByText(/No query is exposed/)).toBeDefined();
    });

    it('binds details to the selected row and clears the scoped selection', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => (queryResult({ data: [{ id: '1', invoiceNumber: 'INV-1' }, { id: '2', invoiceNumber: 'INV-2' }] })),
        }));
        const table = element('invoices', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice', dataKey: 'id' }, {
            columns: [element('c1', 'core:column', { property: 'invoiceNumber', label: 'Invoice #' })],
        });

        renderWithData(<><StageTable element={table} slots={{}} /><BindingProbe path='data.invoices.invoiceNumber' /></>);
        const second = (await screen.findByText('INV-2')).closest('tr')!;

        fireEvent.click(second);
        expect(screen.getByLabelText('selection').textContent).toEqual('INV-2');
        fireEvent.click(screen.getByRole('button', { name: 'Clear selection' }));
        expect(screen.getByLabelText('selection').textContent).toEqual('');
        fireEvent.keyDown(screen.getByText('INV-1').closest('tr')!, { key: 'Enter' });
        expect(screen.getByLabelText('selection').textContent).toEqual('INV-1');
    });

    it('keeps selection scoped to independent table instances', async () => {
        vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/customers') return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'C1', name: 'Customer one' }, { id: 'C2', name: 'Customer two' }] })) });
            return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'P1', name: 'Product one' }, { id: 'P2', name: 'Product two' }] })) });
        }));
        const customers = element('customers', 'core:table', { route: '/api/customers', typeName: 'Customers', dataKey: 'id' }, {
            columns: [element('customer-name', 'core:column', { property: 'name', label: 'Customer' })],
        });
        const products = element('products', 'core:table', { route: '/api/products', typeName: 'Products', dataKey: 'id' }, {
            columns: [element('product-name', 'core:column', { property: 'name', label: 'Product' })],
        });

        renderWithData(<><StageTable element={customers} slots={{}} /><StageTable element={products} slots={{}} /><BindingProbe label='customer' path='data.customers.name' /><BindingProbe label='product' path='data.products.name' /></>);
        fireEvent.click((await screen.findByText('Customer two')).closest('tr')!);
        fireEvent.click((await screen.findByText('Product one')).closest('tr')!);

        expect(screen.getByLabelText('customer').textContent).toEqual('Customer two');
        expect(screen.getByLabelText('product').textContent).toEqual('Product one');
        fireEvent.click(screen.getAllByRole('button', { name: 'Clear selection' })[0]);
        expect(screen.getByLabelText('customer').textContent).toEqual('');
        expect(screen.getByLabelText('product').textContent).toEqual('Product one');
    });

    it('resolves typed data context and query result bindings', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => (queryResult({ data: [{ id: '1', invoiceNumber: 'INV-1' }] })),
        }));
        const table = element('invoices', 'core:table', { route: '/api/sales/invoices/all-invoices', query: 'AllInvoices', typeName: 'Invoice', dataKey: 'id' }, {
            columns: [element('invoice-number', 'core:column', { property: 'invoiceNumber', label: 'Invoice' })],
        });

        renderWithData(<>
            <StageTable element={table} slots={{}} />
            <BindingProbe label='data' path={{ kind: 'dataContext', path: 'invoiceNumber' }} />
            <BindingProbe label='query' path={{ kind: 'queryResult', query: 'AllInvoices', path: 'invoiceNumber' }} />
        </>);
        fireEvent.click((await screen.findByText('INV-1')).closest('tr')!);

        expect(screen.getByLabelText('data').textContent).toEqual('INV-1');
        expect(screen.getByLabelText('query').textContent).toEqual('INV-1');
    });

    it('uses the shared typed resolver for nested component paths, null behavior and diagnostics', async () => {
        const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
        renderWithData(<>
            <ComponentOutput componentId='editor' path='value.text' value='Nested title' />
            <BindingProbe label='component' path={{ kind: 'componentProperty', componentId: 'editor', componentPropertyPath: 'value.text' }} />
            <BindingProbe label='preserve' path={{ kind: 'dataContext', path: 'missing', nullBehavior: 'preserve' }} />
            <BindingProbe label='type' path={{ kind: 'literal', path: '', value: 'not a number', expectedValueType: 'number' }} />
            <BindingProbe label='mode' path={{ kind: 'dataContext', path: 'missing', mode: 'twoWay' }} />
        </>);

        await waitFor(() => expect(screen.getByLabelText('component').textContent).toEqual('Nested title'));
        expect(screen.getByLabelText('preserve').textContent).toEqual('');
        expect(warn.mock.calls.map(call => String(call[0])).join('\n')).toContain('bindingTypeMismatch');
        expect(warn.mock.calls.map(call => String(call[0])).join('\n')).toContain('unsupportedTwoWayBinding');
        warn.mockRestore();
    });

    it('rebinds query arguments from selection without leaking stale arguments', async () => {
        const fetched = vi.fn((input: RequestInfo | URL) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/customers') return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'C1', name: 'Customer one' }, { id: 'C2', name: 'Customer two' }] })) });
            return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [] })) });
        });
        vi.stubGlobal('fetch', fetched);
        const customers = element('customers', 'core:table', { route: '/api/customers', typeName: 'Customers', dataKey: 'id' }, {
            columns: [element('customer-name', 'core:column', { property: 'name', label: 'Customer' })],
        });
        const invoices = element('invoices', 'core:table', { route: '/api/invoices', query: 'InvoicesForCustomer', typeName: 'Invoices', queryArguments: { customerId: { path: 'data.customers.id' } } }, {
            columns: [element('invoice-number', 'core:column', { property: 'invoiceNumber', label: 'Invoice' })],
        });

        renderWithData(<><StageTable element={customers} slots={{}} /><StageTable element={invoices} slots={{}} /></>);
        fireEvent.click((await screen.findByText('Customer two')).closest('tr')!);

        await waitFor(() => expect(fetched).toHaveBeenCalledWith(new URL('http://localhost:3000/api/invoices?customerId=C2'), expect.anything()));
    });

    it('publishes selected rows as exact component outputs, including dotted ids', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => (queryResult({ data: [{ id: 'W1', title: 'Work one' }, { id: 'W2', title: 'Work two' }] })),
        }));
        const table = element('work.items.table', 'core:table', { route: '/api/work-items', typeName: 'WorkItems', dataKey: 'id' }, {
            columns: [element('title', 'core:column', { property: 'title', label: 'Title' })],
        });

        renderWithData(<>
            <StageTable element={table} slots={{}} />
            <BindingProbe label='component-id' path={{ kind: 'componentProperty', componentId: 'work.items.table', componentPropertyPath: 'id', path: 'id' }} />
            <BindingProbe label='component-title' path={{ kind: 'componentProperty', componentId: 'work.items.table', componentPropertyPath: 'title', path: 'title' }} />
        </>);
        fireEvent.click((await screen.findByText('Work two')).closest('tr')!);

        expect(screen.getByLabelText('component-id').textContent).toEqual('W2');
        expect(screen.getByLabelText('component-title').textContent).toEqual('Work two');
    });

    it('suppresses dependent queries on null selection and ignores stale async responses', async () => {
        let resolveFirstComments: ((response: Response) => void) | undefined;
        const fetched = vi.fn((input: RequestInfo | URL) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/work-items') {
                return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'A', title: 'Item A' }, { id: 'B', title: 'Item B' }] })) } as Response);
            }

            if (url === 'http://localhost:3000/api/comments?workItemId=A') {
                return new Promise<Response>(resolve => { resolveFirstComments = resolve; });
            }

            if (url === 'http://localhost:3000/api/comments?workItemId=B') {
                return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'B-comment', text: 'B comment' }] })) } as Response);
            }

            return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'unfiltered', text: 'Unfiltered comment' }] })) } as Response);
        });
        vi.stubGlobal('fetch', fetched);
        const workItems = element('workItems', 'core:table', { route: '/api/work-items', typeName: 'WorkItems', dataKey: 'id' }, {
            columns: [element('title', 'core:column', { property: 'title', label: 'Title' })],
        });
        const comments = element('comments', 'core:table', {
            route: '/api/comments',
            query: 'CommentsForWorkItem',
            typeName: 'Comments',
            dataKey: 'id',
            queryArguments: { workItemId: { kind: 'componentProperty', componentId: 'workItems', componentPropertyPath: 'id', path: 'id' } },
        }, {
            columns: [element('comment-text', 'core:column', { property: 'text', label: 'Comment' })],
        });

        renderWithData(<><StageTable element={workItems} slots={{}} /><StageTable element={comments} slots={{}} /></>);
        fireEvent.click((await screen.findByText('Item A')).closest('tr')!);
        await waitFor(() => expect(fetched).toHaveBeenCalledWith(new URL('http://localhost:3000/api/comments?workItemId=A'), expect.anything()));
        fireEvent.click(screen.getByText('Item B').closest('tr')!);
        expect(await screen.findByText('B comment')).toBeDefined();

        resolveFirstComments?.({ ok: true, json: async () => (queryResult({ data: [{ id: 'A-comment', text: 'A comment' }] })) } as Response);
        await new Promise(resolve => setTimeout(resolve, 0));
        expect(screen.queryByText('A comment')).toBeNull();

        fireEvent.click(screen.getAllByRole('button', { name: 'Clear selection' })[0]);
        await waitFor(() => expect(screen.queryByText('B comment')).toBeNull());
        expect(fetched.mock.calls.map(call => String(call[0]))).not.toContain('http://localhost:3000/api/comments');
        expect(screen.queryByText('Unfiltered comment')).toBeNull();
    });
});

describe('a native command form', () => {
    it('opens from a routed authored action', async () => {
        const fetched = vi.fn();
        vi.stubGlobal('fetch', fetched);
        const action = element('create-action', 'core:action', {
            command: 'CreateWorkItem',
            label: 'Create work item',
            route: '/api/workspaces/tracking/create-work-item/create-work-item',
            fields: [{ name: 'title', label: 'Title' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { CreateWorkItem: '/api/workspaces/tracking/create-work-item/create-work-item' }, queries: {} }} locale='en' locales={['en']} screen='WorkItemList'>
                    <StageAction element={action} slots={{}} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.click(screen.getByRole('button', { name: 'Create work item' }));

        expect(await screen.findByLabelText('Title')).toBeDefined();
        expect(screen.queryByText(/not exposed as an API yet/)).toBeNull();
    });

    it('opens from an authored action routed only by the registered command routes', async () => {
        vi.stubGlobal('fetch', vi.fn());
        const action = element('rename-action', 'core:action', {
            command: 'RenameWorkItem',
            label: 'Rename',
            fields: [{ name: 'title', label: 'Title' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RenameWorkItem: '/api/workspaces/tracking/rename-work-item' }, queries: {} }} locale='en' locales={['en']} screen='WorkItemDetails'>
                    <StageAction element={action} slots={{}} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByRole('button', { name: 'Rename' }).hasAttribute('disabled')).toBe(false);
        fireEvent.click(screen.getByRole('button', { name: 'Rename' }));
        expect(await screen.findByLabelText('Title')).toBeDefined();
    });

    it('stays disabled when neither the element nor the registered routes route the command', () => {
        vi.stubGlobal('fetch', vi.fn());
        const action = element('close-action', 'core:action', { command: 'CloseWorkItem', label: 'Close' });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RenameWorkItem: '/api/workspaces/tracking/rename-work-item' }, queries: {} }} locale='en' locales={['en']} screen='WorkItemDetails'>
                    <StageAction element={action} slots={{}} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByRole('button', { name: 'Close' }).hasAttribute('disabled')).toBe(true);
        expect(screen.getByRole('button', { name: 'Close' }).getAttribute('title')).toBe('This command is not exposed as an API yet');
    });

    it('does not use a registered proxy for an ambiguous command form or action', () => {
        const fetched = vi.fn();
        vi.stubGlobal('fetch', fetched);
        const command = 'IssueInvoice.Issue';
        const route = '/api/billing/issue-invoice';
        const properties = {
            command,
            metadataStatus: 'ambiguous',
            metadataError: 'STAGE-SCREEN-008: Ambiguous command reference',
            fields: [{ name: 'invoiceId', label: 'Invoice ID' }],
        };

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { [command]: route }, queries: {} }} locale='en' locales={['en']} screen='Desk'>
                    <StageCommandForm element={element('invoice-form', 'Stage:commandForm', { ...properties, submitLabel: 'Submit invoice' })} />
                    <StageAction element={element('invoice-action', 'core:action', { ...properties, label: 'Issue invoice' })} slots={{}} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByText(/STAGE-SCREEN-008/)).toBeDefined();
        expect(screen.queryByRole('button', { name: 'Submit invoice' })).toBeNull();
        const action = screen.getByRole('button', { name: 'Issue invoice' });
        expect(action.hasAttribute('disabled')).toBe(true);
        fireEvent.click(action);
        expect(screen.queryByRole('dialog')).toBeNull();
        expect(fetched).not.toHaveBeenCalled();
    });

    it('fails closed when command field and schema metadata are missing', () => {
        const fetched = vi.fn();
        vi.stubGlobal('fetch', fetched);
        const form = element('create-form', 'Stage:commandForm', { command: 'CreateWorkItem', label: 'Create work item' });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { CreateWorkItem: '/api/workspaces/tracking/create-work-item' }, queries: {} }} locale='en' locales={['en']} screen='WorkItemList'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByText(/has no form fields or schema metadata/)).toBeDefined();
        expect(screen.queryByRole('button', { name: 'Create work item' })).toBeNull();
        expect(fetched).not.toHaveBeenCalled();
    });

    it('preserves intentionally parameterless commands', async () => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetched);
        const form = element('refresh-form', 'Stage:commandForm', { command: 'RefreshDashboard', label: 'Refresh dashboard', schema: JSON.stringify({ required: [], properties: {} }) });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RefreshDashboard: '/api/dashboard/refresh' }, queries: {} }} locale='en' locales={['en']} screen='Dashboard'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.click(screen.getByRole('button', { name: 'Refresh dashboard' }));

        await waitFor(() => expect(fetched).toHaveBeenCalled());
        expect(fetched.mock.calls[0][1]).toEqual(expect.objectContaining({ method: 'POST', body: JSON.stringify({}) }));
    });

    it.each([
        ['CreateWorkItem', '/api/workspaces/tracking/create-work-item', [{ name: 'workItemId', label: 'Work item ID' }, { name: 'title', label: 'Title' }], { 'Work item ID': '00000000-0000-0000-0000-000000000001', Title: 'First item' }],
        ['RenameWorkItem', '/api/workspaces/tracking/rename-work-item', [{ name: 'workItemId', label: 'Work item ID' }, { name: 'title', label: 'New title' }], { 'Work item ID': '00000000-0000-0000-0000-000000000001', 'New title': 'Renamed item' }],
        ['AddComment', '/api/workspaces/tracking/add-comment', [{ name: 'commentId', label: 'Comment ID' }, { name: 'workItemId', label: 'Work item ID' }, { name: 'text', label: 'Text' }], { 'Comment ID': '00000000-0000-0000-0000-000000000002', 'Work item ID': '00000000-0000-0000-0000-000000000001', Text: 'A comment' }],
    ])('validates and submits the canonical %s command form', async (command, route, fields, values) => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetched);
        const form = element(`${command}-form`, 'Stage:commandForm', { command, label: command, fields });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { [command]: route }, queries: {} }} locale='en' locales={['en']} screen='WorkItemList'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.click(screen.getByRole('button', { name: command }));
        await waitFor(() => expect(screen.getByLabelText(fields[0].label).getAttribute('aria-invalid')).toEqual('true'));
        expect(fetched).not.toHaveBeenCalled();

        for (const [label, value] of Object.entries(values)) {
            fireEvent.change(screen.getByLabelText(label), { target: { value } });
        }
        fireEvent.click(screen.getByRole('button', { name: command }));

        await waitFor(() => expect(fetched).toHaveBeenCalled());
        expect(String(fetched.mock.calls[0][0])).toEqual(`http://localhost:3000${route}`);
        expect(fetched.mock.calls[0][1].method).toEqual('POST');
    });

    it('keeps invalid required fields inside the native form boundary', async () => {
        const fetched = vi.fn();
        vi.stubGlobal('fetch', fetched);
        const form = element('order-form', 'Stage:commandForm', {
            command: 'RegisterOrder',
            label: 'Register order',
            fields: [{ name: 'orderNumber', label: 'Order #' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterOrder: '/api/orders/register' }, queries: {} }} locale='en' locales={['en']} screen='Orders'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.click(screen.getByRole('button', { name: 'Register order' }));

        await waitFor(() => expect(screen.getByLabelText('Order #').getAttribute('aria-invalid')).toEqual('true'));
        expect(fetched).not.toHaveBeenCalled();
    });

    it('consumes the Scene 4.12 command form geometry contract', () => {
        const form = element('profile-form', 'Stage:commandForm', {
            command: 'RegisterProfile',
            label: 'Register profile',
            generationMode: FormGenerationMode.Auto,
            layout: {
                columns: [
                    {
                        index: 1,
                        width: { unit: FormWidthUnit.Pixels, value: 192 },
                        minWidth: { unit: FormWidthUnit.Pixels, value: 160 },
                    },
                    {
                        index: 2,
                        width: { unit: FormWidthUnit.Fraction, value: 2 },
                        maxWidth: { unit: FormWidthUnit.Percent, value: 60 },
                    },
                ],
                placements: [
                    { field: 'name', row: 1, column: 1, width: { unit: FormWidthUnit.Pixels, value: 144 } },
                    { field: 'enabled', row: 1, column: 2 },
                    { field: 'amount', row: 2, column: 1, columnSpan: 2, width: { unit: FormWidthUnit.Percent, value: 50 } },
                    { field: 'dueDate', row: 3, column: 1, rowSpan: 2 },
                ],
                columnGap: { unit: FormWidthUnit.Pixels, value: 16 },
                rowGap: { unit: FormWidthUnit.Pixels, value: 12 },
            },
            schema: JSON.stringify({
                required: ['name', 'enabled', 'amount', 'dueDate'],
                properties: {
                    name: { type: 'string' },
                    enabled: { type: 'boolean' },
                    amount: { type: 'number' },
                    dueDate: { type: 'string', format: 'date' },
                },
            }),
        });

        const { container } = renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterProfile: '/api/profiles/register' }, queries: {} }} locale='en' locales={['en']} screen='Profiles'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByLabelText('Name')).toBeDefined();
        expect(screen.getByLabelText('Enabled')).toBeDefined();
        expect(screen.getByLabelText('Amount')).toBeDefined();
        expect(screen.getByLabelText('Due date')).toBeDefined();
        const shell = container.querySelector('.stage-command-form') as HTMLElement;
        const layout = container.querySelector('.stage-command-form__layout') as HTMLElement;
        const amount = container.querySelector('[data-field="amount"]') as HTMLElement;
        const dueDate = container.querySelector('[data-field="dueDate"]') as HTMLElement;
        expect(shell.dataset.generationMode).toEqual(FormGenerationMode.Auto);
        expect(layout.style.gridTemplateColumns).toContain('minmax(160px, 192px)');
        expect(layout.style.gridTemplateColumns).toContain('minmax(0, 2fr)');
        expect(getComputedStyle(layout).columnGap).toEqual('16px');
        expect(getComputedStyle(layout).rowGap).toEqual('12px');
        expect(amount.dataset.row).toEqual('2');
        expect(amount.dataset.column).toEqual('1');
        expect(amount.style.gridColumn).toEqual('1 / span 2');
        expect(getComputedStyle(amount).width).toEqual('50%');
        expect(dueDate.style.gridRow).toEqual('3 / span 2');
        shell.style.width = '20rem';
        expect(getComputedStyle(layout).gridTemplateColumns).toContain('minmax(160px, 192px)');
        shell.style.width = '60rem';
        expect(getComputedStyle(layout).gridTemplateColumns).toContain('minmax(0, 2fr)');
        expect(screen.getByText(/Column 2 combines a fractional width with maxWidth/)).toBeDefined();
    });

    it('reports unsupported field-level fractional widths instead of dropping them silently', () => {
        const form = element('profile-form', 'Stage:commandForm', {
            command: 'RegisterProfile',
            label: 'Register profile',
            layout: {
                columns: [{ index: 1, width: { unit: FormWidthUnit.Fraction, value: 1 } }],
                placements: [{ field: 'name', row: 1, column: 1, width: { unit: FormWidthUnit.Fraction, value: 1 } }],
            },
            fields: [{ name: 'name', label: 'Name' }],
        });

        const { container } = renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterProfile: '/api/profiles/register' }, queries: {} }} locale='en' locales={['en']} screen='Profiles'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByText(/fractional field width/)).toBeDefined();
        expect((container.querySelector('[data-field="name"]') as HTMLElement).style.width).toEqual('');
    });

    it('keeps dirty field values when a query refresh updates Stage data', async () => {
        registerTestQueries({});
        let reads = 0;
        vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/orders') {
                reads += 1;
                return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: String(reads), orderNumber: `O-${reads}` }] })) });
            }

            return Promise.resolve({ ok: true, json: async () => commandResult() });
        }));
        const table = element('orders', 'core:table', { route: '/api/orders', typeName: 'Orders', dataKey: 'id' }, {
            columns: [element('order-number', 'core:column', { property: 'orderNumber', label: 'Order' })],
        });
        const form = element('order-form', 'Stage:commandForm', {
            command: 'RegisterOrder',
            label: 'Register order',
            fields: [{ name: 'orderNumber', label: 'Order #' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterOrder: '/api/orders/register' }, queries: {} }} locale='en' locales={['en']} screen='Orders'>
                    <StageTable element={table} slots={{}} />
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        await screen.findByText('O-1');
        fireEvent.change(screen.getByLabelText('Order #'), { target: { value: 'O-99' } });

        dataChanged();

        expect(await screen.findByText('O-2')).toBeDefined();
        expect((screen.getByLabelText('Order #') as HTMLInputElement).value).toEqual('O-99');
    });

    it('keeps dirty field values across equivalent scene reloads and layout-only rebinds', () => {
        const form = element('order-form', 'Stage:commandForm', {
            command: 'RegisterOrder',
            label: 'Register order',
            fields: [{ name: 'orderNumber', label: 'Order #' }],
            schema: JSON.stringify({ required: ['orderNumber'], properties: { orderNumber: { type: 'string' } } }),
        });
        const viewFor = (formElement: typeof form) => (
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterOrder: '/api/orders/register' }, queries: {} }} locale='en' locales={['en']} screen='Orders'>
                    <StageCommandForm element={formElement} />
                </StageDataProvider>
            </PrimeReactProvider>
        );
        const { rerender } = renderWithoutProvider(viewFor(form));
        fireEvent.change(screen.getByLabelText('Order #'), { target: { value: 'O-99' } });

        rerender(viewFor(JSON.parse(JSON.stringify(form)) as typeof form));
        expect((screen.getByLabelText('Order #') as HTMLInputElement).value).toEqual('O-99');

        const layoutOnlyChange = JSON.parse(JSON.stringify(form)) as typeof form;
        layoutOnlyChange.properties.layout = {
            columns: [{ index: 1, width: { unit: FormWidthUnit.Fraction, value: 1 } }],
            placements: [{ field: 'orderNumber', row: 1, column: 1 }],
        };
        rerender(viewFor(layoutOnlyChange));
        expect((screen.getByLabelText('Order #') as HTMLInputElement).value).toEqual('O-99');
    });

    it('posts valid native command values and refreshes scoped queries', async () => {
        registerTestQueries({});
        let reads = 0;
        const fetched = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/orders') {
                reads += 1;
                return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: String(reads), orderNumber: `O-${reads}` }] })) });
            }

            if (init?.method === 'POST') return Promise.resolve({ ok: true, json: async () => commandResult() });
            return Promise.resolve({ ok: false, json: async () => ({}) });
        });
        vi.stubGlobal('fetch', fetched);
        const table = element('orders', 'core:table', { route: '/api/orders', typeName: 'Orders', dataKey: 'id' }, {
            columns: [element('order-number', 'core:column', { property: 'orderNumber', label: 'Order' })],
        });
        const form = element('order-form', 'Stage:commandForm', {
            command: 'RegisterOrder',
            label: 'Register order',
            fields: [{ name: 'orderNumber', label: 'Order #' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterOrder: '/api/orders/register' }, queries: {} }} locale='en' locales={['en']} screen='Orders'>
                    <StageTable element={table} slots={{}} />
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(await screen.findByText('O-1')).toBeDefined();
        fireEvent.change(screen.getByLabelText('Order #'), { target: { value: 'O-3' } });
        fireEvent.click(screen.getByRole('button', { name: 'Register order' }));

        await waitFor(() => expect(fetched.mock.calls.some(call => String(call[0]).endsWith('/api/orders/register')
            && (call[1] as RequestInit | undefined)?.method === 'POST'
            && (call[1] as RequestInit | undefined)?.body === JSON.stringify({ orderNumber: 'O-3' }))).toBe(true));
        expect(await screen.findByText('O-2')).toBeDefined();
    });

    it('posts command arguments resolved from input value outputs and selected items', async () => {
        registerTestQueries({});
        const fetched = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
            if (init?.method === 'POST') return Promise.resolve({ ok: true, json: async () => commandResult() });
            return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: 'W2', workItemId: 'W2', title: 'Work two' }] })) });
        });
        vi.stubGlobal('fetch', fetched);
        const table = element('work.items', 'core:table', { route: '/api/work-items', typeName: 'WorkItems', dataKey: 'id' }, {
            columns: [element('title', 'core:column', { property: 'title', label: 'Title' })],
        });
        const form = element('comment-form', 'Stage:commandForm', {
            command: 'AddComment',
            label: 'Add comment',
            fields: [{ name: 'workItemId', label: 'Work item' }, { name: 'text', label: 'Comment' }],
            arguments: [
                { name: 'workItemId', source: 'component.work.items.workItemId' },
                { name: 'text', source: 'component.comment.input.value' },
            ],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { AddComment: '/api/comments/add' }, queries: {} }} locale='en' locales={['en']} screen='Comments'>
                    <ComponentOutput componentId='comment.input' path='value' value='Looks good' />
                    <StageTable element={table} slots={{}} />
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        fireEvent.click((await screen.findByText('Work two')).closest('tr')!);
        await waitFor(() => expect((screen.getByLabelText('Work item') as HTMLInputElement).value).toEqual('W2'));
        expect((screen.getByLabelText('Comment') as HTMLInputElement).value).toEqual('Looks good');
        fireEvent.click(screen.getByRole('button', { name: 'Add comment' }));

        await waitFor(() => expect(fetched.mock.calls.some(call => String(call[0]).endsWith('/api/comments/add')
            && (call[1] as RequestInit | undefined)?.body === JSON.stringify({ workItemId: 'W2', text: 'Looks good' }))).toBe(true));
    });

    it('leaves a field empty when its argument source resolves to nothing', () => {
        const form = element('comment-form', 'Stage:commandForm', {
            command: 'AddComment',
            label: 'Add comment',
            fields: [{ name: 'text', label: 'Comment' }],
            arguments: [{ name: 'text', source: 'component.missing.input.value' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { AddComment: '/api/comments/add' }, queries: {} }} locale='en' locales={['en']} screen='Comments'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect((screen.getByLabelText('Comment') as HTMLInputElement).value).toEqual('');
    });

    it('treats an explicit empty required list as optional command input', async () => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetched);
        const form = element('order-form', 'Stage:commandForm', {
            command: 'RegisterOrder',
            label: 'Register order',
            fields: [{ name: 'amount', label: 'Amount' }, { name: 'note', label: 'Note' }],
            schema: JSON.stringify({
                required: [],
                properties: {
                    amount: { type: ['number', 'null'] },
                    note: { type: 'string' },
                },
            }),
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterOrder: '/api/orders/register' }, queries: {} }} locale='en' locales={['en']} screen='Orders'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.click(screen.getByRole('button', { name: 'Register order' }));

        await waitFor(() => expect(fetched).toHaveBeenCalled());
        expect(screen.getByLabelText('Amount').getAttribute('aria-invalid')).not.toEqual('true');
        expect(fetched.mock.calls[0][1]).toEqual(expect.objectContaining({ method: 'POST', body: JSON.stringify({}) }));
    });

    it('fails visibly for object and array command schema fields it cannot describe', () => {
        const form = element('payload-form', 'Stage:commandForm', {
            command: 'SubmitPayload',
            label: 'Submit payload',
            fields: [{ name: 'payload', label: 'Payload' }, { name: 'tags', label: 'Tags' }],
            schema: JSON.stringify({
                required: ['payload'],
                properties: {
                    payload: { type: 'object' },
                    tags: { type: 'array' },
                },
            }),
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { SubmitPayload: '/api/payloads/submit' }, queries: {} }} locale='en' locales={['en']} screen='Payloads'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );

        expect(screen.getByText(/Payload.*object fields are not supported/)).toBeDefined();
        expect(screen.getByText(/Tags.*array fields are not supported/)).toBeDefined();
        expect(screen.queryByRole('button', { name: 'Submit payload' })).toBeNull();
    });

    it('uses form metadata, command route lookup and validation feedback', async () => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult({ isSuccess: false, isValid: false, validationResults: [{ severity: 0, message: 'Order number is required', members: ['orderNumber'] }] }) });
        vi.stubGlobal('fetch', fetched);
        const form = element('order-form', 'Stage:commandForm', {
            command: 'RegisterOrder',
            label: 'Register order',
            fields: [{ name: 'orderNumber', label: 'Order #' }],
        });

        renderWithoutProvider(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { RegisterOrder: '/api/orders/register' }, queries: {} }} locale='en' locales={['en']} screen='Orders'>
                    <StageCommandForm element={form} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.change(screen.getByLabelText('Order #'), { target: { value: 'O-1' } });
        fireEvent.click(screen.getByRole('button', { name: 'Register order' }));

        await waitFor(() => expect(fetched).toHaveBeenCalled());
        expect(String(fetched.mock.calls[0][0])).toContain('/api/orders/register');
        expect(fetched.mock.calls[0][1]).toEqual(expect.objectContaining({
            method: 'POST',
            body: JSON.stringify({ orderNumber: 'O-1' }),
        }));
        expect((await screen.findAllByText('Order number is required')).length).toBeGreaterThan(0);
    });
});

describe('a synthesized action', () => {
    const action = element('action', 'core:action', {
        command: 'RegisterInvoice',
        label: 'Register invoice',
        route: '/api/sales/invoices/register-invoice',
        schema: JSON.stringify({ properties: { invoiceNumber: { type: 'string' }, amount: { type: 'number' } } }),
    });

    it('posts the modeled command with the values entered', async () => {
        const fetchMock = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetchMock);

        render(<StageAction element={action} slots={{}} />);
        fireEvent.click(screen.getByRole('button', { name: 'Register invoice' }));
        fireEvent.change(screen.getByLabelText('Invoice number'), { target: { value: 'INV-7' } });
        fireEvent.change(screen.getByLabelText('Amount'), { target: { value: '13' } });
        fireEvent.blur(screen.getByLabelText('Amount'));
        fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Register invoice' }));

        // The action also asks the server, before it runs, whether the command is available; that pre-flight is not the command.
        const submitted = () => fetchMock.mock.calls.filter(([url]) => !String(url).endsWith('/validate'));
        await waitFor(() => expect(submitted()).not.toHaveLength(0));
        expect(String(submitted()[0][0])).toContain('/api/sales/invoices/register-invoice');
        expect(submitted()[0][1]).toEqual(expect.objectContaining({
            method: 'POST',
            body: JSON.stringify({ invoiceNumber: 'INV-7', amount: 13 }),
        }));
    });

    it('closes the dialog its form was opened in once the command succeeded, so the next step of a wizard is reachable', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() }));

        render(<StageAction element={action} slots={{}} />);
        fireEvent.click(screen.getByRole('button', { name: 'Register invoice' }));
        fireEvent.change(screen.getByLabelText('Invoice number'), { target: { value: 'INV-7' } });
        fireEvent.change(screen.getByLabelText('Amount'), { target: { value: '13' } });
        fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Register invoice' }));

        await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
        expect(screen.getByRole('button', { name: 'Register invoice' })).toBeDefined();
    });

    it('shows the validation the command rejected with', async () => {
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
            ok: true,
            json: async () => commandResult({ isSuccess: false, isValid: false, validationResults: [{ severity: 0, message: 'Invoice number is required', members: ['invoiceNumber'] }] }),
        }));

        render(<StageAction element={action} slots={{}} />);
        fireEvent.click(screen.getByRole('button', { name: 'Register invoice' }));
        fireEvent.change(screen.getByLabelText('Invoice number'), { target: { value: 'INV-7' } });
        fireEvent.change(screen.getByLabelText('Amount'), { target: { value: '13' } });
        fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Register invoice' }));

        expect((await screen.findAllByText('Invoice number is required')).length).toBeGreaterThan(0);
    });

    it('refreshes scoped queries after a successful command', async () => {
        let queryReads = 0;
        const fetched = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/sales/invoices/all-invoices') {
                queryReads += 1;
                const invoiceNumber = queryReads === 1 ? 'INV-1' : 'INV-2';
                return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ id: invoiceNumber, invoiceNumber }] })) });
            }

            if (init?.method === 'POST') return Promise.resolve({ ok: true, json: async () => commandResult() });
            return Promise.resolve({ ok: false, json: async () => ({}) });
        });
        vi.stubGlobal('fetch', fetched);
        const table = element('invoices', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice', dataKey: 'id' }, {
            columns: [element('invoice-number', 'core:column', { property: 'invoiceNumber', label: 'Invoice' })],
        });

        renderWithData(<><StageTable element={table} slots={{}} /><StageAction element={action} slots={{}} /></>);
        expect(await screen.findByText('INV-1')).toBeDefined();
        fireEvent.click(screen.getByRole('button', { name: 'Register invoice' }));
        fireEvent.change(screen.getByLabelText('Invoice number'), { target: { value: 'INV-8' } });
        fireEvent.change(screen.getByLabelText('Amount'), { target: { value: '14' } });
        fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Register invoice' }));

        expect(await screen.findByText('INV-2')).toBeDefined();
    });

    it('reads its queries again once an asynchronous projection has had time to apply the command', async () => {
        let queryReads = 0;
        let commandAnswered = false;
        let readsWhenAnswered = 0;
        const fetched = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/sales/invoices/all-invoices') {
                queryReads += 1;

                // The projection catches up only after the command's own refresh has already read the old state.
                const projected = commandAnswered && queryReads > readsWhenAnswered + 1;
                const rows = projected ? [{ id: 'INV-1', invoiceNumber: 'INV-1' }, { id: 'INV-8', invoiceNumber: 'INV-8' }] : [{ id: 'INV-1', invoiceNumber: 'INV-1' }];
                return Promise.resolve({ ok: true, json: async () => (queryResult({ data: rows })) });
            }

            if (init?.method === 'POST' && url.endsWith('/validate')) return Promise.resolve({ ok: true, json: async () => commandResult() });
            if (init?.method === 'POST') {
                commandAnswered = true;
                readsWhenAnswered = queryReads;
                return Promise.resolve({ ok: true, json: async () => commandResult() });
            }

            return Promise.resolve({ ok: false, json: async () => ({}) });
        });
        vi.stubGlobal('fetch', fetched);
        const table = element('invoices', 'core:table', { route: '/api/sales/invoices/all-invoices', typeName: 'Invoice', dataKey: 'id' }, {
            columns: [element('invoice-number', 'core:column', { property: 'invoiceNumber', label: 'Invoice' })],
        });

        renderWithData(<><StageTable element={table} slots={{}} /><StageAction element={action} slots={{}} /></>);
        expect(await screen.findByText('INV-1')).toBeDefined();
        fireEvent.click(screen.getByRole('button', { name: 'Register invoice' }));
        fireEvent.change(screen.getByLabelText('Invoice number'), { target: { value: 'INV-8' } });
        fireEvent.change(screen.getByLabelText('Amount'), { target: { value: '14' } });
        fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Register invoice' }));

        expect(await screen.findByText('INV-8', {}, { timeout: 2_000 })).toBeDefined();
    });
});

describe('a scoped query lifecycle', () => {
    function QueryProbe({ customerId }: { customerId: string }) {
        registerTestQueries({ Details: '/api/details' });
        const query = useStageQuery({ scope: 'details', name: 'Details', route: '/api/details', arguments: { customerId } });
        return <output aria-label='query-result'>{String(query.rows[0]?.invoiceNumber ?? '')}</output>;
    }

    function RebindingQuery() {
        const [customerId, setCustomerId] = useState('C1');
        return (
            <>
                <button type='button' onClick={() => setCustomerId('C2')}>Select C2</button>
                <QueryProbe customerId={customerId} />
            </>
        );
    }

    it('ignores stale requests and keeps the newest result', async () => {
        let resolveFirst: ((value: Response) => void) | undefined;
        const fetched = vi.fn((input: RequestInfo | URL) => {
            const url = String(input);
            if (url === 'http://localhost:3000/api/details?customerId=C1') {
                return new Promise<Response>(resolve => { resolveFirst = resolve; });
            }

            return Promise.resolve({ ok: true, json: async () => (queryResult({ data: [{ invoiceNumber: 'INV-C2' }] })) } as Response);
        });
        vi.stubGlobal('fetch', fetched);

        renderWithData(<RebindingQuery />);
        fireEvent.click(screen.getByRole('button', { name: 'Select C2' }));
        expect(await screen.findByText('INV-C2')).toBeDefined();
        resolveFirst?.({ ok: true, json: async () => (queryResult({ data: [{ invoiceNumber: 'INV-C1' }] })) } as Response);
        await waitFor(() => expect(screen.getByLabelText('query-result').textContent).toEqual('INV-C2'));
    });
});

describe('adjacent command actions', () => {
    const actionOf = (id: string, command: string, extra: Record<string, unknown> = {}) => element(id, 'core:action', { command, route: `/api/${command}`, ...extra });
    const variants = () => screen.getAllByRole('button').map(button => button.getAttribute('data-variant'));

    it('should make the first action primary and the next one secondary, unless an emphasis is authored', async () => {
        registerTestCommand('RegisterOpportunity', '/api/RegisterOpportunity');
        registerTestCommand('ArchiveOpportunity', '/api/ArchiveOpportunity');
        registerTestCommand('PromoteOpportunity', '/api/PromoteOpportunity');
        renderWithoutProvider(<div>
            <StageAction element={actionOf('a', 'RegisterOpportunity')} slots={{}} />
            <StageAction element={actionOf('b', 'ArchiveOpportunity')} slots={{}} />
            <StageAction element={actionOf('c', 'PromoteOpportunity', { emphasis: 'primary' })} slots={{}} />
        </div>);

        await waitFor(() => expect(variants()).toEqual(['solid', 'outline', 'solid']));
    });
});

describe('adjacent command toolbar items', () => {
    const ToolbarItem = stageComponents['core:toolbarItem'];
    const itemOf = (id: string, target: string, extra: Record<string, unknown> = {}) => element(id, 'core:toolbarItem', { name: id, kind: 'Action', label: id, target, ...extra });
    const variants = () => screen.getAllByRole('button').map(button => button.getAttribute('data-variant'));

    it('should keep the first item primary, make the next secondary and honor an authored emphasis', async () => {
        registerTestCommand('RegisterOpportunity', '/api/RegisterOpportunity');
        registerTestCommand('ArchiveOpportunity', '/api/ArchiveOpportunity');
        registerTestCommand('PromoteOpportunity', '/api/PromoteOpportunity');
        renderWithoutProvider(<div>
            <ToolbarItem element={itemOf('a', 'RegisterOpportunity')} slots={{}} />
            <ToolbarItem element={itemOf('b', 'ArchiveOpportunity')} slots={{}} />
            <ToolbarItem element={itemOf('c', 'PromoteOpportunity', { emphasis: 'primary' })} slots={{}} />
        </div>);

        await waitFor(() => expect(variants()).toEqual(['solid', 'outline', 'solid']));
    });

    it('should render an authored quiet item as quiet, also as the first one', async () => {
        registerTestCommand('RegisterOpportunity', '/api/RegisterOpportunity');
        registerTestCommand('ArchiveOpportunity', '/api/ArchiveOpportunity');
        renderWithoutProvider(<div>
            <ToolbarItem element={itemOf('a', 'RegisterOpportunity', { emphasis: 'quiet' })} slots={{}} />
            <ToolbarItem element={itemOf('b', 'ArchiveOpportunity', { emphasis: 'secondary' })} slots={{}} />
        </div>);

        await waitFor(() => expect(variants()).toEqual(['ghost', 'outline']));
    });
});
