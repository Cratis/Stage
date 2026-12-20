// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { defaultServerQuerySearchDebounceMilliseconds } from '@cratis/components/DataTables';
import type { ExternalComponent } from '@cratis/scene.model';

interface TableSearch {
    argument: string;
    label: string;
}

/**
 * The modeled `search` of a table: the text argument its box fills and the label it is named by.
 */
export function tableSearchOf(element: ExternalComponent): TableSearch | undefined {
    const search = element.properties?.search;
    if (search === null || typeof search !== 'object') return undefined;
    const { argument, label } = search as Record<string, unknown>;
    if (typeof argument !== 'string' || argument === '') return undefined;
    return { argument, label: typeof label === 'string' && label !== '' ? label : 'Search' };
}

/**
 * Gives a table the search box its screen declared, and the query argument that box settles on.
 *
 * The argument follows the box after the same pause the Components data table uses, and an empty box sends no argument at all,
 * so the query answers every row until someone types.
 */
export function useTableSearch(element: ExternalComponent): { box: ReactNode; argumentValues: Record<string, string> } {
    const search = tableSearchOf(element);
    const [text, setText] = useState('');
    const [settled, setSettled] = useState('');

    useEffect(() => {
        const timer = setTimeout(() => setSettled(text.trim()), defaultServerQuerySearchDebounceMilliseconds);
        return () => clearTimeout(timer);
    }, [text]);

    const argument = search?.argument;
    const argumentValues = useMemo(() => (argument === undefined || settled === '' ? {} : { [argument]: settled }), [argument, settled]);

    if (!search) return { box: null, argumentValues };

    return {
        box: <input type='search' className='stage-table-search' aria-label={search.label} placeholder={search.label} value={text} onChange={event => setText(event.target.value)} />,
        argumentValues
    };
}
