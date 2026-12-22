// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, chai, describe, it, vi } from 'vitest';
import { PrimeReactProvider } from '@primereact/core';
import { FormGenerationMode } from '@cratis/scene.model';
import { RegisteredForm, commandResult } from '../testing/commands';
import { queryResult, registerTestQueries } from '../testing/queries';
import { StageDataProvider } from '../stageData';
import { element } from '../testElements';

chai.should();

const reference = { query: 'AllCategories', value: 'categoryId', label: 'name' };
const schema = JSON.stringify({ type: 'object', required: ['categoryId'], properties: {
    categoryId: { type: 'integer', 'x-reference': reference },
} });
const routes = { commands: { RegisterProduct: '/api/product' }, queries: { AllCategories: '/api/categories' } };
const rows = [{ categoryId: 42, name: 'Tools' }, { categoryId: 42, name: 'Tools (copy)' }, { categoryId: '42', name: 'Garden' }, { categoryId: '42', name: 'Garden (copy)' }];
const form = element('product', 'Stage:commandForm', { command: 'RegisterProduct', label: 'Register', schema, generationMode: FormGenerationMode.Auto });

function view() {
    registerTestQueries(routes.queries);
    return render(<PrimeReactProvider><StageDataProvider routes={routes} routesReady parameters={{}} locale='en' locales={['en']} screen='Product'>
        <RegisteredForm element={form} />
    </StageDataProvider></PrimeReactProvider>);
}

function fetched() {
    const fetch = vi.fn((url: RequestInfo | URL, _init?: RequestInit) => Promise.resolve({ ok: true, json: async () =>
        String(url).includes('categories') ? queryResult({ data: rows }) : commandResult() }));
    vi.stubGlobal('fetch', fetch);
    return fetch;
}

describe('when the query repeats a key', () => {
    afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); globalThis.localStorage?.clear(); });

    it('should offer each typed key once', async () => {
        fetched();
        view();
        await screen.findByRole('option', { name: 'Tools' });
        screen.getByRole('option', { name: 'Garden' });
        (screen.queryByRole('option', { name: 'Tools (copy)' }) === null).should.equal(true);
        (screen.queryByRole('option', { name: 'Garden (copy)' }) === null).should.equal(true);
    });

    it.each([{ name: 'Tools', categoryId: 42 }, { name: 'Garden', categoryId: '42' }])('should submit the key of the chosen $name row', async ({ name, categoryId }) => {
        const fetch = fetched();
        view();
        const option = await screen.findByRole('option', { name }) as HTMLOptionElement;
        fireEvent.change(screen.getByRole('combobox', { name: 'Category id' }), { target: { value: option.value } });
        fireEvent.click(screen.getByRole('button', { name: 'Register' }));
        await waitFor(() => fetch.mock.calls.some(([url]) => String(url).includes('/api/product')).should.equal(true));
        const posted = fetch.mock.calls.find(([url]) => String(url).includes('/api/product'))!;
        JSON.parse(String(posted[1]?.body)).categoryId.should.equal(categoryId);
    });
});
