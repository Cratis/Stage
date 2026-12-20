// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { PrimeReactProvider } from '@primereact/core/config';
import { afterEach, expect, it, vi } from 'vitest';
import { App } from './App';
import { registerStageLibrary } from './blueprint';
import { primeReactLibrary } from './primereact';
import { stageTheme } from './stageTheme';
import { element } from './testElements';
import { commandResult, registerTestCommand } from './testing/commands';
import { queryResult, registerTestQueries } from './testing/queries';
import { fireEvent, render, screen, waitFor, within } from './testing/render';

const book = { id: '11111111-1111-1111-1111-111111111111', title: 'Dune', author: 'Frank Herbert', isbn: '9780441013593' };
const properties = { id: { type: 'string', format: 'uuid' }, title: { type: 'string' }, author: { type: 'string' }, isbn: { type: 'string' } };
const fields = [{ name: 'title', label: 'Title' }, { name: 'author', label: 'Author' }, { name: 'isbn', label: 'ISBN' }];
const populateSource = { itemBinding: { path: 'item' } };
const schema = JSON.stringify({ type: 'object', required: Object.keys(properties), properties });
const route = '/api/library/books/edit-book';
const routes = { commands: { EditBook: route }, queries: { AllBooks: '/api/library/books/all-books' }, commandSchemas: { EditBook: schema } };

function sceneFor(rowMenu: boolean, withFormDeclaration: boolean) {
    const action = element('edit', 'core:action', {
        command: 'EditBook', label: 'Edit', actionSubject: 'item', subjectInputs: { id: { subject: 'item.id' } },
        schema, fields, generationMode: 'manual', form: 'EditBookForm', populateSource, route, method: 'POST',
        ...(rowMenu ? { presentation: { placement: 'row-menu' } } : {}),
    });
    const table = element('books', 'core:table', { typeName: 'Book', query: 'AllBooks' }, {
        columns: [element('title', 'core:column', { property: 'title', label: 'Title' })],
    });
    return { layouts: [], screenTemplates: [], screens: [{
        name: 'Books', layout: 'AppShell', contributions: [], behaviors: [],
        forms: withFormDeclaration ? [{ name: 'EditBookForm', forCommand: 'EditBook', generationMode: 'manual', fields, populateSource }] : [],
        slotContent: { content: [action, table] },
    }] };
}

function respond(payload: unknown, status = 200): Promise<Response> {
    return Promise.resolve({ ok: status === 200, status, json: async () => payload } as Response);
}

function openBooks(rowMenu: boolean, withFormDeclaration: boolean) {
    registerStageLibrary('PrimeReact', primeReactLibrary);
    vi.stubGlobal('ResizeObserver', class {
        observe() {}
        unobserve() {}
        disconnect() {}
    });
    registerTestQueries(routes.queries);
    registerTestCommand('EditBook', route, properties);
    const fetched = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === 'stage/scene') return respond(sceneFor(rowMenu, withFormDeclaration));
        if (url === 'stage/routes') return respond(routes);
        if (url.endsWith(routes.queries.AllBooks)) return respond(queryResult({ data: [book] }));
        if (init?.method === 'POST' && (url.endsWith(route) || url.endsWith(`${route}/validate`))) return respond(commandResult());
        return respond({}, 404);
    });
    vi.stubGlobal('fetch', fetched);
    globalThis.history.replaceState(null, '', '#/Books');
    render(<PrimeReactProvider theme={stageTheme}><App /></PrimeReactProvider>);
    return fetched;
}

afterEach(() => {
    vi.unstubAllGlobals();
    globalThis.history.replaceState(null, '', '#');
});

it.each([
    ['after selecting the row with a declared form', false, true],
    ['after selecting the row with an enriched action', false, false],
    ['from the row menu without selecting the row', true, false],
] as const)(
    'populates an item action form %s and submits its unchanged values', async (_placement, rowMenu, withFormDeclaration) => {
        const fetched = openBooks(rowMenu, withFormDeclaration);
        const title = await screen.findByText(book.title);
        if (rowMenu) {
            fireEvent.click(screen.getByRole('button', { name: `Actions for ${book.title}` }));
            fireEvent.mouseDown(await screen.findByRole('menuitem', { name: 'Edit' }), { button: 0, detail: 1 });
        } else {
            fireEvent.click(title);
            const edit = screen.getByRole<HTMLButtonElement>('button', { name: 'Edit' });
            await waitFor(() => expect(edit.disabled).toBe(false));
            fireEvent.click(edit);
        }

        const dialog = within(await screen.findByRole('dialog', { name: 'Edit' }));
        expect(dialog.getByLabelText<HTMLInputElement>('Title', { exact: false }).value).toBe(book.title);
        expect(dialog.getByLabelText<HTMLInputElement>('Author', { exact: false }).value).toBe(book.author);
        expect(dialog.getByLabelText<HTMLInputElement>('ISBN', { exact: false }).value).toBe(book.isbn);
        fireEvent.click(dialog.getByRole('button', { name: 'Edit' }));

        const submission = () => fetched.mock.calls.find(([input, init]) => init?.method === 'POST' && String(input).endsWith(route));
        await waitFor(() => expect(submission()).toBeDefined());
        expect(JSON.parse(String(submission()?.[1]?.body))).toEqual(book);
    },
);
