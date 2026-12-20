// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { PrimeReactProvider } from '@primereact/core';
import { QueryFor, QueryResult } from '@cratis/arc/queries';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { StageTable } from './stageComponents';
import { StageDataProvider } from './stageData';
import { registerTestQueries } from './testing/queries';
import { element } from './testElements';

const searching = (label?: string) => element('books', 'core:table', {
    query: 'SearchBooks',
    typeName: 'Book',
    search: { query: 'SearchBooks', argument: 'search', fields: ['title'], ...(label ? { label } : {}) }
}, { columns: [element('title', 'core:column', { property: 'title', label: 'Title' })] });

function show(table: ReturnType<typeof searching>) {
    return render(<PrimeReactProvider><StageDataProvider routes={undefined} locale='en' locales={['en']} screen='Books'><StageTable element={table} slots={{}} /></StageDataProvider></PrimeReactProvider>);
}

describe('a table whose screen declares a search', () => {
    beforeEach(() => {
        registerTestQueries({ SearchBooks: '/books/search' });
        vi.useFakeTimers({ shouldAdvanceTime: true });
    });
    afterEach(() => {
        vi.useRealTimers();
        vi.restoreAllMocks();
    });

    it('queries with the trimmed text after the debounce, and with no argument when the box is empty', async () => {
        const perform = vi.spyOn(QueryFor.prototype, 'perform').mockResolvedValue(QueryResult.empty([{ title: 'Moby Dick' }]));
        show(searching('Find a book'));
        await waitFor(() => expect(perform).toHaveBeenCalledTimes(1));
        expect(perform).toHaveBeenLastCalledWith({});

        fireEvent.change(screen.getByRole('searchbox', { name: 'Find a book' }), { target: { value: '  moby ' } });
        expect(perform).toHaveBeenCalledTimes(1);
        await act(async () => { await vi.advanceTimersByTimeAsync(300); });
        await waitFor(() => expect(perform).toHaveBeenLastCalledWith({ search: 'moby' }));

        fireEvent.change(screen.getByRole('searchbox', { name: 'Find a book' }), { target: { value: '   ' } });
        await act(async () => { await vi.advanceTimersByTimeAsync(300); });
        await waitFor(() => expect(perform).toHaveBeenLastCalledWith({}));
    });

    it('names the box Search when the screen gives no label', async () => {
        vi.spyOn(QueryFor.prototype, 'perform').mockResolvedValue(QueryResult.empty([]));
        show(searching());
        expect(await screen.findByRole('searchbox', { name: 'Search' })).toBeDefined();
    });

    it('draws no box for a table without a search', async () => {
        vi.spyOn(QueryFor.prototype, 'perform').mockResolvedValue(QueryResult.empty([]));
        show(element('books', 'core:table', { query: 'SearchBooks', typeName: 'Book' }, { columns: [] }));
        await screen.findByRole('table');
        expect(screen.queryByRole('searchbox')).toBeNull();
    });
});
